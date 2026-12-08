using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts
{
    public interface IReviewRepository
    {
        void AddReview(Review review);

        Task RemoveReviewAsync(int reviewId);

        Task<Review?> GetReviewAsync(int reviewId);

        Task<IEnumerable<Review>> GetAllReviewsAsync();

        Task<IEnumerable<Review>> GetReviewsByMovieIdAsync(int movieId);
    }
}
