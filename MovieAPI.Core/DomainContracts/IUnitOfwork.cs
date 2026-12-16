using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts
{
    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/design" />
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

        /// <summary>Runs a service write in one transaction, including its checks and any saves.</summary>
        /// <remarks>
        /// Nested calls share the outer transaction. Return validation failures before modifying data.
        /// The action can be repeated after a database deadlock, so keep external side effects outside it.
        /// </remarks>
        Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action);
    }
}
