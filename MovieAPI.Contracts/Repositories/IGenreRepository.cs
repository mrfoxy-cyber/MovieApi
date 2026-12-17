using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Contracts.Repositories;

public interface IGenreRepository
{
    Task<PagedResult<GenreDTO>> GetAllGenresAsync(PagingParameters paging);
    Task<GenreDTO?> GetGenreAsync(int genreId);
    Task<GenreDTO?> GetGenreByNameAsync(string name);
    Task<PagedResult<GenreDTO>> GetGenresWithoutMoviesAsync(PagingParameters paging);
    Task<GenreDTO?> GetGenreByMovieIdAsync(int movieId);

    // Stage changes only. ServiceTransaction completes creation results after saving.
    Func<GenreDTO> StageInsert(string name);
    Task<GenreDTO?> StageUpdateAsync(int genreId, string name);
    Task<bool> StageDeleteAsync(int genreId);
}
