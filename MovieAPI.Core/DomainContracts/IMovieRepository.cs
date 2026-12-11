using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts
{
    public interface IMovieRepository
    {
        Task<IEnumerable<Movie>> GetAllAsync();
        Task<Movie?> GetAsync(int id);
        Task<Movie?> GetForCastAssignmentAsync(int id);
        Task<bool> AnyAsync(int id);
        Task<bool> AnyByGenreAsync(int genreId);
        Task<PagedResult<Movie>> GetFilteredAsync(string? genre, int? year, string? actor,string? title, PagingParameters paging);
        Task<Movie?> GetWithActorsAsync(int id);
        Task<Movie?> GetDetailsAsync(int id);
        Task<Movie?> GetForUpdateAsync(int id);
        Task<Languages?> GetLanguageAsync(int id);
        Task<Currencies?> GetCurrencyAsync(int id);

        // These methods only stage changes; SaveChangesAsync persists them.
        void StageMovieAddition(Movie movie);
        void StageMovieUpdate(Movie movie);
        void MarkMovieForDeletion(Movie movie);
    }
}
