using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts;

public interface IReviewRepository
{
    Task<ReviewDTO?> GetReviewAsync(int reviewId);
    Task<PagedResult<ReviewDTO>> GetReviewsAsync(PagingParameters paging, int? movieId = null);

    // Stage changes only; the interceptor saves them and then builds creation results.
    Task<Func<ReviewDTO>> StageInsertAsync(int movieId, ReviewCreateDTO request);
    Task<bool> StageDeleteAsync(int reviewId);
}
