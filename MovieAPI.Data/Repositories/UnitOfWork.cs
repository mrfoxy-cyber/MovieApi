using System;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Models;
using MovieAPI.Core.Errors;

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
            _reviewRefresh = new ReviewRefresh(context, rules, clock ?? TimeProvider.System);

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
            RunInTransactionAsync(SavePendingChangesAsync, maxDeadlockRetries: 0);

        /// <summary>PendingChangesReader asks ValidationService to check written fields before looking up related rows. BusinessRuleValidator checks the combined references, duplicates and deletions, then compares the final cast and budget with the limits for the proposed genre.</summary>
        /// <remarks>EF Core writes the rows and SQL Server checks keys, constraints and the budget minimum. AfterSaveAsync uses the save plan to refresh affected reviews. An exception rolls back both the edits and the refresh.</remarks>
        private async Task<int> SavePendingChangesAsync()
        {
            var reader = new PendingChangesReader(_context, _validation, _rules);
            var plan = await BeforeSaveAsync(reader);
            var saved = await _context.SaveChangesAsync();
            reader.ResolveGeneratedKeys(plan);
            await AfterSaveAsync(plan, reader.SettingsChanged);
            return saved;
        }

        /// <summary>Stop the save on the first returned error. Only a valid batch receives a review plan and locks its affected movies.</summary>
        private async Task<ReviewRefreshPlan> BeforeSaveAsync(PendingChangesReader reader)
        {
            var changes = await reader.ReadAsync(GetBusinessRuleSettingsAsync);
            _rules.Validate(changes).ThrowIfInvalid();
            var plan = _rules.PlanReviewRefresh(changes);
            await reader.LockMoviesAsync(plan);
            return plan;
        }

        // BR-003 start
        /// <summary>Refresh visibility after SQL has assigned keys and stored any year corrections, while the transaction is still open.</summary>
        /// <remarks>A settings change can alter the limit used by this very save. Clear the cached row before calculating the new limits.</remarks>
        private async Task AfterSaveAsync(ReviewRefreshPlan plan, bool settingsChanged)
        {
            // A partial settings edit requires the complete saved row on the next read.
            if (settingsChanged) _transactionSettings = null;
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
        private async Task<T> RunInTransactionAsync<T>(Func<Task<T>> action, int maxDeadlockRetries)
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
