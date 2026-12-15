using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts;

public sealed record GenreMovieStats(int LargestCast, decimal? LargestBudget, string? Currency);

public interface IGenreRepository
{
    Task<PagedResult<GenreDTO>> GetAllGenresAsync(PagingParameters paging);
    Task<List<GenreMovieStats>> GetMovieStatsByCurrencyAsync(int genreId);
    Task<GenreDTO?> GetGenreAsync(int genreId);
    Task<GenreDTO?> GetGenreByNameAsync(string name);
    Task<PagedResult<GenreDTO>> GetGenresWithoutMoviesAsync(PagingParameters paging);
    Task<GenreDTO?> GetGenreByMovieIdAsync(int movieId);

    // Stage changes only; the interceptor saves them and then builds creation results.
    Func<GenreDTO> StageInsert(GenreWriteDTO request);
    Task<GenreDTO?> StageUpdateAsync(int genreId, GenreWriteDTO request);
    Task<bool> StageDeleteAsync(int genreId);
}
