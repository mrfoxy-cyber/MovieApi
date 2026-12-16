using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.DTOs;

namespace MovieAPI.Core.DomainContracts
{
    public interface IMovieRepository
    {
        Task<MovieDTO?> GetForCastAssignmentAsync(int id);
        Task<bool> AnyAsync(int id);
        Task<PagedResult<MovieSummaryDTO>> GetFilteredAsync(string? genre, int? year, string? actor, string? title, PagingParameters paging);
        Task<MovieDTO?> GetSummaryAsync(int id);
        Task<MovieDTO?> GetWithActorsAsync(int id);
        Task<MovieDTO?> GetDetailsAsync(int id);
        Task<Languages?> GetLanguageAsync(int id);
        Task<Currencies?> GetCurrencyAsync(int id);
        Task<Func<MovieDTO>> StageInsertAsync(MovieDTO proposed);
        Task StageUpdateAsync(MovieDTO proposed, bool updateDetails = true);
        // True when this movie gains its first details row, false for a replacement.
        Task<bool> StagePutDetailsAsync(int id, MovieDetailsUpdateDTO request);
        Task<bool> StageDeleteDetailsAsync(int id);
        Task<bool> StageDeleteAsync(int id);

    }
}
