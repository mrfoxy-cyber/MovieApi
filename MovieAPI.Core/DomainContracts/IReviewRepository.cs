using MovieAPI.Core.Models;

using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts
{
    public interface IReviewRepository
    {
        Task<Review?> GetReviewAsync(int reviewId);

        Task<PagedResult<Review>> GetReviewsAsync(PagingParameters paging, int? movieId = null);

        // These methods only stage changes; SaveChangesAsync persists them.
        void StageReviewAddition(Review review);
        void MarkReviewForDeletion(Review review);
    }
}
