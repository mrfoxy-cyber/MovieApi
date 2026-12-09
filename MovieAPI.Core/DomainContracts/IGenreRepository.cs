using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts
{
    public interface IGenreRepository
    {
        Task<PagedResult<Genre>> GetAllGenresAsync(PagingParameters pagingParameters);
        Task<Genre?> GetGenreAsync(int genreId);

        Task<Genre?> GetGenreByNameAsync(string name);

        Task<PagedResult<Genre>> GetGenresWithoutMoviesAsync(PagingParameters pagingParameters);

        Task<Genre?> GetGenreByMovieIdAsync(int movieId);

        // These methods only stage changes; SaveChangesAsync persists them.
        void StageGenreAddition(Genre genre);
        void MarkGenreForDeletion(Genre genre);
    }
}
