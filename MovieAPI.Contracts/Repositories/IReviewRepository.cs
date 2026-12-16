using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;

namespace MovieAPI.Contracts.Repositories;

public interface IReviewRepository
{
    Task<ReviewLookupResult> GetReviewAsync(int reviewId);
    Task<PagedResult<ReviewDTO>> GetReviewsAsync(PagingParameters paging, int? movieId = null);

    // Stage changes only; the interceptor saves them and then builds creation results.
    Task<Func<ReviewDTO>> StageInsertAsync(int movieId, ReviewWrite request);
    Task<bool> StageDeleteAsync(int reviewId);
}
