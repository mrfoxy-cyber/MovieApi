using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts
{
    public interface IActorRepository
    {
        Task<Actor?> GetActorAsync(int actorId);
        Task<Actor?> GetActorWithMoviesAsync(int actorId);

        Task<Actor?> GetActorByPersonIdAsync(int personId);

        Task<PagedResult<Actor>> GetAllActorsAsync(PagingParameters paging);

        Task<IEnumerable<Actor>> GetActorsWithoutMoviesAsync();

        Task<PagedResult<Actor>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging);
        Task<PagedResult<Actor>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging);
        Task<PagedResult<Actor>> GetActorsByMovieTitleAsync(string title, PagingParameters paging);

        Task<Actor?> GetActorForVerificationAsync(int actorId);

        // These methods only stage changes; SaveChangesAsync persists them.
        void StageActorAddition(Actor actor);
        void MarkActorForDeletion(Actor actor);

        // Pass a tracked actor whose Movies collection has been loaded,
        // for example by GetActorWithMoviesAsync. No database lookup occurs here.
        void StageActorAssignmentToMovie(Actor actor, Movie movie);
        void StageActorRemovalFromMovie(Actor actor, Movie movie);
    }
}
