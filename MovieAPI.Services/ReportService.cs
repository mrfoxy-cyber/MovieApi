using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs.Reports;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Services;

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
