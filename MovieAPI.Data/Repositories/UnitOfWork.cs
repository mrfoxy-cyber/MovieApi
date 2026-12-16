using System;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using MovieAPI.Core.Errors;

namespace MovieAPI.Data.Repositories
{
    public class UnitOfWork : IUnitOfwork
    {
        private readonly MovieContext _context;
        private readonly BusinessRuleValidator _validator;
        private readonly ReviewRefresh _reviewRefresh;
        private (Guid TransactionId, BusinessRuleSettings Settings)? _transactionSettings;

        public IMovieRepository Movies { get; }
        public IActorRepository Actors { get; }
        public IReviewRepository Reviews { get; }
        public IGenreRepository Genres { get; }
        public IPersonRepository Persons { get; }
        public IReportRepository Reports { get; }

        public UnitOfWork(MovieContext context, TimeProvider? clock = null)
        {
            _context = context;
            _validator = new BusinessRuleValidator(context, GetBusinessRuleSettingsAsync);
            _reviewRefresh = new ReviewRefresh(context, clock ?? TimeProvider.System);

            Movies = new MovieRepository(context);
            Actors = new ActorRepository(context);
            Reviews = new ReviewRepository(context);
            Genres = new GenreRepository(context);
            Persons = new PersonRepository(context);
            Reports = new ReportRepository(context);
        }

        public Task<BusinessRuleSettings> GetBusinessRuleSettingsAsync() => ReadSettingsAsync();

        // BR-003 start
        private async Task<BusinessRuleSettings> ReadSettingsAsync(CancellationToken cancellationToken = default)
        {
            // Nested service calls and saves share the current transaction. Standalone reads stay fresh.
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

        public bool HasPendingChanges() => _context.ChangeTracker.HasChanges();

        public Task<int> SaveChangesAsync() =>
            // A standalone save has already staged its changes. Only the full service
            // operation can replay them safely after a deadlock.
            RunInTransactionAsync(SavePendingChangesAsync, maxDeadlockRetries: 0);

        private async Task<int> SavePendingChangesAsync()
        {
            var plan = await BeforeSaveAsync();
            var saved = await _context.SaveChangesAsync();
            await AfterSaveAsync(plan);
            return saved;
        }

        private Task<SavePlan> BeforeSaveAsync()
        {
            var entries = _context.ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .ToArray();
            return _validator.ValidateAsync(entries);
        }

        // BR-003 start
        // Generated IDs and final years are available here. The transaction is still open.
        private async Task AfterSaveAsync(SavePlan plan)
        {
            // A partial settings edit requires the complete saved row on the next read.
            if (plan.SettingsChanged) _transactionSettings = null;
            if (!plan.Reviews.RequiresRefresh) return;

            var settings = await GetBusinessRuleSettingsAsync();
            await _reviewRefresh.ApplyAsync(plan.Reviews, settings);
        }

        public Task RefreshActiveReviewsAsync(CancellationToken cancellationToken = default) =>
            RefreshAllReviewsAsync(scheduled: false, cancellationToken);

        public Task<TimeSpan> RunScheduledReviewRefreshAsync(CancellationToken cancellationToken = default) =>
            RefreshAllReviewsAsync(scheduled: true, cancellationToken);

        private Task<TimeSpan> RefreshAllReviewsAsync(bool scheduled, CancellationToken cancellationToken) =>
            ExecuteInTransactionAsync(async () =>
            {
                // One settings row drives the schedule and every movie limit in this transaction.
                var settings = await ReadSettingsAsync(cancellationToken);
                if (!scheduled || settings.AutomaticReviewRefreshEnabled)
                    await _reviewRefresh.ApplyAsync(new ReviewRefreshPlan { AllMovies = true }, settings, cancellationToken);

                return TimeSpan.FromMinutes(settings.ReviewRefreshIntervalMinutes);
            });
        // BR-003 finish

        public Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action) =>
            RunInTransactionAsync(action, maxDeadlockRetries: 2);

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
