using MovieAPI.Core.Models;
using MovieAPI.Contracts.ServiceResults;

namespace MovieAPI.Contracts.Repositories
{
    public interface IUnitOfwork
    {
        IMovieRepository Movies { get; }
        IActorRepository Actors { get; }

        IReviewRepository Reviews { get; }

        IGenreRepository Genres { get; }
        IPersonRepository Persons { get; }
        IReportRepository Reports { get; }
        /// <summary>Reuse the settings within a transaction until a save changes them.</summary>
        Task<BusinessRuleSettings> GetBusinessRuleSettingsAsync();
        /// <summary>Reapply the current limits to all movies, including changes made outside the API.</summary>
        Task RefreshActiveReviewsAsync(CancellationToken cancellationToken = default);
        /// <summary>Refresh if enabled and return the interval until the next scheduled run.</summary>
        Task<TimeSpan> RunScheduledReviewRefreshAsync(CancellationToken cancellationToken = default);
        bool HasPendingChanges();
        /// <summary>Validate the pending changes and save them in the same transaction.</summary>
        Task<int> SaveChangesAsync();

        /// <summary>Protect a tagged write through result completion. Use the supplied scope so caller edits stay separate.</summary>
        Task<ServiceResult<T>> ExecuteWriteAsync<T>(Func<IUnitOfwork, Task<ServiceResult<T>>> action);

        /// <summary>Run a replayable operation, including its checks and any saves.</summary>
        /// <remarks>
        /// Calls share one transaction. Return a failed ServiceResult to roll back the operation.
        /// After a failed save or verification, further writes and a successful commit are forbidden.
        /// The action can be repeated after a database deadlock, so keep external side effects outside it.
        /// </remarks>
        Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action);
    }
}
