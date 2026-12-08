using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts
{
    public interface IReviewRepository
    {
        Task<Review?> GetReviewAsync(int reviewId);

        Task<IEnumerable<Review>> GetAllReviewsAsync();

        Task<IEnumerable<Review>> GetReviewsByMovieIdAsync(int movieId);

        // These methods only stage changes; SaveChangesAsync persists them.
        void StageReviewAddition(Review review);
        void MarkReviewForDeletion(Review review);
    }
}
