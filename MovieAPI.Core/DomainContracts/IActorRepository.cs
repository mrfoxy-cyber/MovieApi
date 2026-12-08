using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts
{
    public interface IActorRepository
    {
        void AddActor(Actor actor);
        void RemoveActor(Actor actor);

        Task AssignActorToMovieAsync(int movieId, int actorId);
        Task RemoveActorFromMovieAsync(int movieId, int actorId);

        Task<Actor?> GetActorAsync( int actorId);

        Task<Actor?> GetActorByPersonIdAsync(int personId);

        Task<IEnumerable<Actor>> GetAllActorsAsync();

        Task<IEnumerable<Actor>> GetActorsWithoutMoviesAsync();

        Task<IEnumerable<Actor>> GetActorsByMovieIdAsync(int movieId);
    }
}
