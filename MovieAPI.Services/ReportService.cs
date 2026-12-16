using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs.Reports;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Services;

/// <summary>ReportService forwards the six read-only report requests to the repository in the current request scope.</summary>
/// <remarks>
/// ServiceManager constructs this service without a proxy. Report reads run outside the serializable
/// write transaction. Counts, page contents and nested rows may reflect different commits.
/// Keep filtering and ranking in the query so paging happens after the winners are selected.
/// </remarks>
internal sealed class ReportService(IUnitOfwork unitOfWork) : IReportService
{
    public Task<PagedResult<MovieReportDTO>> GetTopFivePerGenreAsync(PagingParameters paging) =>
        unitOfWork.Reports.GetTopFivePerGenreAsync(paging);

    public Task<PagedResult<GenreReportDTO>> GetAverageRatingsAsync(PagingParameters paging) =>
        unitOfWork.Reports.GetAverageRatingsAsync(paging);

    public Task<PagedResult<ActorReportDTO>> GetMostActiveActorsAsync(PagingParameters paging) =>
        unitOfWork.Reports.GetMostActiveActorsAsync(paging);

    public Task<PagedResult<MovieReportDTO>> GetLongestPerCountryAsync(PagingParameters paging) =>
        unitOfWork.Reports.GetLongestPerCountryAsync(paging);

    public Task<MovieReportDTO?> GetMovieWithMostReviewsAsync() =>
        unitOfWork.Reports.GetMovieWithMostReviewsAsync();

    public Task<PagedResult<GenreReportDTO>> GetPopularGenresAsync(PagingParameters paging) =>
        unitOfWork.Reports.GetPopularGenresAsync(paging);
}
