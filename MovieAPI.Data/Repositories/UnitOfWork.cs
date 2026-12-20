using System;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Diagnostics;
using MovieAPI.Contracts.Validation;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Models;
using MovieAPI.Core.Errors;
using MovieAPI.Data.ChangeTracking;
using MovieAPI.Data.Transactions;

namespace MovieAPI.Data.Repositories
{
    internal interface ISaveSteps
    {
        [LogTime("Validation")]
        Task<(TrackedChanges Changes, ValidationPlan Plan, ReviewRefreshPlan Reviews)> ValidatePendingChangesAsync();

        [LogTime]
        Task<int> FlushAsync();

        [LogTime("PostSave")]
        Task CompleteSaveAsync(TrackedChanges changes, ValidationPlan plan, ReviewRefreshPlan reviews);
    }

    /// <summary>Shares one MovieContext across the repositories and coordinates validation, persistence and review refresh.</summary>
    /// <remarks>
    /// A single decision can involve rows from several repositories. Serializable isolation keeps checked
    /// rows and key ranges stable until commit. Competing writers may wait or deadlock, so only operations
    /// that can repeat their reads and reconstruct their edits are eligible for a retry.
    /// </remarks>
    public class UnitOfWork : TransactionalUnitOfWork<MovieContext>, IUnitOfwork, ISaveSteps
    {
        private readonly IValidationService _validation;
        private readonly IBusinessRuleValidator _rules;
        private readonly ReviewRefresh _reviewRefresh;
        private readonly TimeProvider _clock;
        private (Guid TransactionId, BusinessRuleSettings Settings)? _transactionSettings;

        public IMovieRepository Movies { get; }
        public IActorRepository Actors { get; }
        public IReviewRepository Reviews { get; }
        public IGenreRepository Genres { get; }
        public IPersonRepository Persons { get; }
        public IReportRepository Reports { get; }

        public UnitOfWork(MovieContext context, IValidationService validation,
            IBusinessRuleValidator rules, TimeProvider? clock = null,
            ILoggerFactory? loggerFactory = null) : base(context, loggerFactory)
        {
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
            var transaction = Context.Database.CurrentTransaction;
            if (transaction is not null && _transactionSettings is { } cached &&
                cached.TransactionId == transaction.TransactionId)
                return cached.Settings;

            var settings = await Context.Set<BusinessRuleSettings>().AsNoTracking()
                .SingleAsync(s => s.Id == 1, cancellationToken);
            if (transaction is not null)
                _transactionSettings = (transaction.TransactionId, settings);
            return settings;
        }
        // BR-003 finish

        /// <summary>Check the change tracker separately from service success. Repeating an allowed assignment can succeed without producing a write.</summary>
        public bool HasPendingChanges() => Context.ChangeTracker.HasChanges();

        // Only a full service operation can reconstruct its edits on retry.
        public Task<int> SaveChangesAsync() =>
            RunWriteAsync(SavePendingChangesAsync, maxDeadlockRetries: 0);

        /// <summary>Protect the whole service operation, including verification after a save.</summary>
        public Task<ServiceResult<T>> ExecuteWriteAsync<T>(Func<IUnitOfwork, Task<ServiceResult<T>>> action)
        {
            if (!HasPendingChanges()) return RunServiceWriteAsync(action);

            return RunIsolatedWriteAsync(Context.CreateWriteScope,
                scope => new UnitOfWork(scope, _validation, _rules, _clock, LoggerFactory),
                isolated => isolated.RunServiceWriteAsync(action));
        }

        private Task<ServiceResult<T>> RunServiceWriteAsync<T>(Func<IUnitOfwork, Task<ServiceResult<T>>> action) =>
            RunWriteAsync(() => action(this),
                maxDeadlockRetries: 2, accept: result => result.IsSuccess);

        protected override void OnTransactionReset() => _transactionSettings = null;

        protected override BusinessRuleConflictException? MapTransactionError(Exception error) =>
            error.GetBaseException() switch
            {
                SqlException { Number: 2601 } sql
                    when sql.Message.Contains("'IX_MovieMetadata_Title'", StringComparison.Ordinal) =>
                    new BusinessRuleConflictException(ErrorMessages.MovieTitleInUse, sql, nameof(MovieMetadata.Title)),
                SqlException { Number: 2601 } sql
                    when sql.Message.Contains("'IX_Genre_Name'", StringComparison.Ordinal) =>
                    new BusinessRuleConflictException(ErrorMessages.GenreNameInUse, sql, nameof(Genre.Name)),
                SqlException { Number: 51008 } =>
                    new BusinessRuleConflictException("The budget would fall below the minimum.", error),
                _ => null
            };

        /// <summary>Validate pending fields and relationships, write the changes, then check immutable movie snapshots and refresh reviews before commit.</summary>
        /// <remarks>BusinessRuleValidator selects the required facts from an immutable change frontier.
        /// Resolve temporary IDs after the write while EF still has the generated keys.</remarks>
        private async Task<int> SavePendingChangesAsync()
        {
            var steps = TransactionLogInterceptor<ISaveSteps>.Wrap(this, Attempt);
            var (changes, plan, reviews) = await steps.ValidatePendingChangesAsync();
            var saved = await steps.FlushAsync();
            await steps.CompleteSaveAsync(changes, plan, reviews);
            return saved;
        }

        Task<int> ISaveSteps.FlushAsync() => FlushAsync();

        async Task<(TrackedChanges Changes, ValidationPlan Plan, ReviewRefreshPlan Reviews)> ISaveSteps.ValidatePendingChangesAsync()
        {
            var changes = Context.ChangeTracker.CaptureChanges();
            var frontier = changes.Frontier;

            _validation.ValidateFields(frontier).ThrowIfAny();
            var plan = _rules.PlanValidation(frontier);
            return (changes, plan, await BeforeSaveAsync(plan));
        }

        async Task ISaveSteps.CompleteSaveAsync(TrackedChanges changes, ValidationPlan plan, ReviewRefreshPlan reviews)
        {
            if (changes.SettingsChanged) OnTransactionReset();

            if (plan.Limits.ActiveRules.Any())
            {
                var settings = await GetBusinessRuleSettingsAsync();
                await new MovieLimitCheck(Context, _rules).ValidateAsync(plan.Limits, changes, settings);
            }

            changes.ResolveGeneratedKeys(reviews);
            Context.ChangeTracker.AcceptAllChanges();
            await AfterSaveAsync(reviews);
        }

        /// <summary>Collect all errors at each stage. Only load the next stage after its prerequisites pass.</summary>
        private async Task<ReviewRefreshPlan> BeforeSaveAsync(ValidationPlan plan)
        {
            if (!plan.ViewingCountries.IsEmpty)
                plan.ViewingCountries.Select(_rules.ValidateViewingCountry).ThrowIfAny();

            var reader = new PendingChangesReader(Context, plan);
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
            RunWriteAsync(action, maxDeadlockRetries: 2,
                accept: result => result is not IServiceResult { IsSuccess: false });
    }
}
