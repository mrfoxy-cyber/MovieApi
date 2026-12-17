using System;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Models;
using MovieAPI.Core.Errors;
using MovieAPI.Data.ChangeTracking;

namespace MovieAPI.Data.Repositories
{
    /// <summary>Shares one MovieContext across the repositories and coordinates validation, persistence and review refresh.</summary>
    /// <remarks>
    /// A single decision can involve rows from several repositories. Serializable isolation keeps checked
    /// rows and key ranges stable until commit. Competing writers may wait or deadlock, so only operations
    /// that can repeat their reads and reconstruct their edits are eligible for a retry.
    /// </remarks>
    public class UnitOfWork : IUnitOfwork
    {
        private readonly MovieContext _context;
        private readonly IValidationService _validation;
        private readonly IBusinessRuleValidator _rules;
        private readonly ReviewRefresh _reviewRefresh;
        private readonly TimeProvider _clock;
        private long _saveVersion;
        private (Guid TransactionId, BusinessRuleSettings Settings)? _transactionSettings;

        public IMovieRepository Movies { get; }
        public IActorRepository Actors { get; }
        public IReviewRepository Reviews { get; }
        public IGenreRepository Genres { get; }
        public IPersonRepository Persons { get; }
        public IReportRepository Reports { get; }

        public UnitOfWork(MovieContext context, IValidationService validation,
            IBusinessRuleValidator rules, TimeProvider? clock = null)
        {
            _context = context;
            _validation = validation;
            _rules = rules;
            _clock = clock ?? TimeProvider.System;
            _reviewRefresh = new ReviewRefresh(context, rules, _clock);

            var movies = new MovieRepository(context, validation);
            Movies = movies;
            Actors = new ActorRepository(context);
            Reviews = new ReviewRepository(context);
            Genres = new GenreRepository(context);
            Persons = new PersonRepository(context);
            Reports = new ReportRepository(context, movies);
        }

        public Task<BusinessRuleSettings> GetBusinessRuleSettingsAsync() => ReadSettingsAsync();

        /// <summary>Read the settings on first use and cache them under the current transaction ID.</summary>
        /// <remarks>
        /// Nested operations reuse that row. Saving settings invalidates it so a partial edit gets a complete
        /// reread. Commit, rollback and retry discard the cache. Standalone reads always query the database.
        /// Raw SQL inside the same transaction bypasses cache invalidation.
        /// </remarks>
        // BR-003 start
        private async Task<BusinessRuleSettings> ReadSettingsAsync(CancellationToken cancellationToken = default)
        {
            var transaction = _context.Database.CurrentTransaction;
            if (transaction is not null && _transactionSettings is { } cached &&
                cached.TransactionId == transaction.TransactionId)
                return cached.Settings;

            var settings = await _context.Set<BusinessRuleSettings>().AsNoTracking()
                .SingleAsync(s => s.Id == 1, cancellationToken);
            if (transaction is not null)
                _transactionSettings = (transaction.TransactionId, settings);
            return settings;
        }
        // BR-003 finish

        /// <summary>Check the change tracker separately from service success. Repeating an allowed assignment can succeed without producing a write.</summary>
        public bool HasPendingChanges() => _context.ChangeTracker.HasChanges();

        public Task<int> SaveChangesAsync() =>
            // A standalone save has already staged its changes. Only the full service
            // operation can replay them safely after a deadlock.
            _context.Database.CurrentTransaction is { } transaction
                ? WithSavepointAsync(transaction, SavePendingChangesAsync)
                : RunInTransactionAsync(SavePendingChangesAsync, maxDeadlockRetries: 0);

        /// <summary>Protect the whole service operation, including verification after a save.</summary>
        public async Task<ServiceResult<T>> ExecuteWriteAsync<T>(Func<IUnitOfwork, Task<ServiceResult<T>>> action)
        {
            if (!HasPendingChanges()) return await RunWriteAsync(action);

            // Only a caller with unsaved edits needs a separate tracker. Share its SQL transaction.
            await using var scope = _context.CreateWriteScope();
            if (_context.Database.CurrentTransaction is { } transaction)
            {
                scope.Database.SetDbConnection(_context.Database.GetDbConnection());
                await scope.Database.UseTransactionAsync(transaction.GetDbTransaction());
            }
            var isolated = new UnitOfWork(scope, _validation, _rules, _clock);
            try { return await isolated.RunWriteAsync(action); }
            finally { _transactionSettings = null; }
        }

        private Task<ServiceResult<T>> RunWriteAsync<T>(Func<IUnitOfwork, Task<ServiceResult<T>>> action) =>
            _context.Database.CurrentTransaction is { } transaction
                ? WithSavepointAsync(transaction, () => action(this), result => result.IsSuccess)
                : RunInTransactionAsync(() => action(this), maxDeadlockRetries: 2, accept: result => result.IsSuccess);

        /// <summary>Protect earlier saves when joined writes fail. Without savepoints SQL Server must roll back the transaction.</summary>
        private async Task<T> WithSavepointAsync<T>(IDbContextTransaction transaction, Func<Task<T>> action,
            Func<T, bool>? accept = null)
        {
            var before = _saveVersion;
            var savepoint = Guid.NewGuid().ToString("N");
            if (transaction.SupportsSavepoints)
                await transaction.CreateSavepointAsync(savepoint);

            T result;
            try
            {
                result = await action();
            }
            catch
            {
                await RollbackAsync();
                throw;
            }

            if (accept is not null && !accept(result))
            {
                // A normal rejection before saving has no SQL writes to undo. In particular,
                // preserve the caller's earlier saves when MARS disables savepoints.
                if (!transaction.SupportsSavepoints && _saveVersion == before)
                    _context.ChangeTracker.Clear();
                else
                    await RollbackAsync();
            }
            return result;

            async Task RollbackAsync()
            {
                _context.ChangeTracker.Clear();
                _transactionSettings = null;
                // SQL Server may already have rolled back a deadlock victim.
                if (transaction.GetDbTransaction().Connection is not null)
                {
                    if (transaction.SupportsSavepoints)
                        await transaction.RollbackToSavepointAsync(savepoint);
                    else
                        await transaction.RollbackAsync();
                }
            }
        }

        /// <summary>Validate pending fields and relationships, write the changes, then check immutable movie snapshots and refresh reviews before commit.</summary>
        /// <remarks>BusinessRuleValidator selects the required facts from an immutable change frontier.
        /// Resolve temporary IDs after the write while EF still has the generated keys.</remarks>
        private async Task<int> SavePendingChangesAsync()
        {
            var changes = _context.ChangeTracker.CaptureChanges();
            var frontier = changes.Frontier;
            _validation.ValidateFields(frontier).ThrowIfAny();
            var plan = _rules.PlanValidation(frontier);
            var reviews = await BeforeSaveAsync(plan);
            var saved = await _context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            _saveVersion++;
            if (changes.SettingsChanged) _transactionSettings = null;
            if (plan.Limits.ActiveRules.Any())
            {
                var settings = await GetBusinessRuleSettingsAsync();
                await new MovieLimitCheck(_context, _rules).ValidateAsync(plan.Limits, changes, settings);
            }

            changes.ResolveGeneratedKeys(reviews);
            _context.ChangeTracker.AcceptAllChanges();
            await AfterSaveAsync(reviews);
            return saved;
        }

        /// <summary>Collect all errors at each stage. Only load the next stage after its prerequisites pass.</summary>
        private async Task<ReviewRefreshPlan> BeforeSaveAsync(ValidationPlan plan)
        {
            var reader = new PendingChangesReader(_context, plan);
            if (!plan.References.IsEmpty)
            {
                var missing = await reader.ReadMissingReferencesAsync();
                missing.Select(_rules.MissingReference).ThrowIfAny();
            }

            if (plan.CheckRelationships)
            {
                var relationships = await reader.ReadRelationshipsAsync();
                _rules.ValidateRelationships(plan.Relationships, relationships).ThrowIfAny();
            }

            if (!plan.Amounts.IsEmpty)
            {
                var minimum = plan.MinimumBudget ?? (await GetBusinessRuleSettingsAsync()).MinMovieBudget;
                plan.Amounts.Select(amount => _rules.ValidateMinimumBudget(minimum, amount)).ThrowIfAny();
            }

            if (!plan.CheckReviews) return new ReviewRefreshPlan();
            var reviews = _rules.PlanReviewRefresh(plan, await reader.ReadReviewChangesAsync());
            await _reviewRefresh.LockMoviesAsync(reviews);
            return reviews;
        }

        // BR-003 start
        /// <summary>Refresh visibility after SQL has assigned keys and stored any year corrections, while the transaction is still open.</summary>
        /// <remarks>A settings change can alter the limit used by this very save. Clear the cached row before calculating the new limits.</remarks>
        private async Task AfterSaveAsync(ReviewRefreshPlan plan)
        {
            if (!plan.RequiresRefresh) return;

            var settings = await GetBusinessRuleSettingsAsync();
            await _reviewRefresh.ApplyAsync(plan, settings);
        }

        public Task RefreshActiveReviewsAsync(CancellationToken cancellationToken = default) =>
            RefreshAllReviewsAsync(scheduled: false, cancellationToken);

        public Task<TimeSpan> RunScheduledReviewRefreshAsync(CancellationToken cancellationToken = default) =>
            RefreshAllReviewsAsync(scheduled: true, cancellationToken);

        /// <summary>Use one settings read for the schedule and all movie limits. A manual refresh can still run when automatic refresh is paused.</summary>
        private Task<TimeSpan> RefreshAllReviewsAsync(bool scheduled, CancellationToken cancellationToken) =>
            ExecuteInTransactionAsync(async () =>
            {
                // One settings row drives the schedule and every movie limit in this transaction.
                var settings = await ReadSettingsAsync(cancellationToken);
                var schedule = _rules.GetReviewSchedule(settings, scheduled);
                if (schedule.RunNow)
                    await _reviewRefresh.ApplyAsync(new ReviewRefreshPlan { AllMovies = true }, settings, cancellationToken);

                return schedule.Interval;
            });
        // BR-003 finish

        public Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action) =>
            RunInTransactionAsync(action, maxDeadlockRetries: 2);

        /// <summary>Nested writes join the existing transaction. A standalone save starts its own serializable transaction.</summary>
        /// <remarks>On SQL Server error 1205 the unit of work can replay the full service operation up to twice. It clears tracked changes and reads settings again. A standalone save cannot reconstruct the caller’s earlier work, so it does not retry. Keep external side effects outside a retried operation.</remarks>
        private async Task<T> RunInTransactionAsync<T>(Func<Task<T>> action, int maxDeadlockRetries,
            Func<T, bool>? accept = null)
        {
            if (_context.Database.CurrentTransaction is not null)
                return await action();

            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    // Keep the rows and ranges checked by a business rule stable until commit.
                    await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                    var result = await action();

                    if (accept is not null && !accept(result))
                    {
                        _context.ChangeTracker.Clear();
                        await transaction.RollbackAsync();
                    }
                    else
                        await transaction.CommitAsync();
                    return result;
                }
                catch (Exception ex) when (attempt < maxDeadlockRetries &&
                    ex.GetBaseException() is SqlException { Number: 1205 })
                {
                    // SQL Server rolled back the deadlock victim. Repeat all reads and writes.
                    _context.ChangeTracker.Clear();
                    await Task.Delay(Random.Shared.Next(20, 100));
                }
                catch (Exception ex) when (ex.GetBaseException() is SqlException { Number: 2601 } duplicate &&
                    duplicate.Message.Contains("'IX_MovieMetadata_Title'", StringComparison.Ordinal))
                {
                    _context.ChangeTracker.Clear();
                    throw new BusinessRuleConflictException(ErrorMessages.MovieTitleInUse, ex, nameof(MovieMetadata.Title));
                }
                catch (Exception ex) when (ex.GetBaseException() is SqlException { Number: 51008 })
                {
                    _context.ChangeTracker.Clear();
                    throw new BusinessRuleConflictException("The budget would fall below the minimum.", ex);
                }
                catch
                {
                    _context.ChangeTracker.Clear();
                    throw;
                }
                finally
                {
                    // This attempt has committed or rolled back, including before a deadlock retry.
                    _transactionSettings = null;
                }
            }
        }
    }
}
