using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts
{
    public interface IGenreRepository
    {
        Task<IEnumerable<Genre>> GetAllGenresAsync();
        Task<Genre?> GetGenreAsync(int genreId);

        Task<Genre?> GetGenreByNameAsync(string name);

        Task<IEnumerable<Genre>> GetGenresWithoutMoviesAsync();

        Task<Genre?> GetGenreByMovieIdAsync(int movieId);

        // These methods only stage changes; SaveChangesAsync persists them.
        void StageGenreAddition(Genre genre);
        void MarkGenreForDeletion(Genre genre);
    }
}
