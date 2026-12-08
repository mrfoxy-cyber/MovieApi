using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts
{
    public interface IMovieRepository
    {
        Task<IEnumerable<Movie>> GetAllAsync();
        Task<Movie?> GetAsync(int id);
        Task<bool> AnyAsync(int id);

        // These methods only stage changes; SaveChangesAsync persists them.
        void StageMovieAddition(Movie movie);
        void StageMovieUpdate(Movie movie);
        void MarkMovieForDeletion(Movie movie);
    }
}
