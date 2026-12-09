using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts
{
    public interface IActorRepository
    {
        Task<Actor?> GetActorAsync(int actorId);
        Task<Actor?> GetActorWithMoviesAsync(int actorId);

        Task<Actor?> GetActorByPersonIdAsync(int personId);

        Task<IEnumerable<Actor>> GetAllActorsAsync();

        Task<IEnumerable<Actor>> GetActorsWithoutMoviesAsync();

        Task<IEnumerable<Actor>> GetActorsByMovieIdAsync(int movieId);
        Task<IEnumerable<Actor>> GetActorsByBirthYearAsync(int birthYear);
        Task<IEnumerable<Actor>> GetActorsByMovieTitleAsync(string title);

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
