using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts
{
    public interface IGenreRepository
    {
        Task <IEnumerable<Genre>> GetAllGenresAsync();
        Task<Genre?> GetGenreAsync(int genreId);

        Task<Genre?> GetGenreByNameAsync(string name);

        Task<Genre?> GetGenreWithoutMoviesAsync();

        Task<Genre?> GetGenreByMovieIdAsync(int movieId);

        Task AddGenreAsync(Genre genre);

        Task RemoveGenreAsync(int genreId);
    }
}
