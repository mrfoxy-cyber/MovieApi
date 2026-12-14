using MovieAPI.Core.DTOs.Reports;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts;

public interface IReportRepository
{
    Task<PagedResult<MovieReportDTO>> GetTopFivePerGenreAsync(PagingParameters paging);
    Task<PagedResult<GenreReportDTO>> GetAverageRatingsAsync(PagingParameters paging);
    Task<PagedResult<ActorReportDTO>> GetMostActiveActorsAsync(PagingParameters paging);
    Task<PagedResult<MovieReportDTO>> GetLongestPerCountryAsync(PagingParameters paging);
    Task<MovieReportDTO?> GetMovieWithMostReviewsAsync();
    Task<PagedResult<GenreReportDTO>> GetPopularGenresAsync(PagingParameters paging);
}
