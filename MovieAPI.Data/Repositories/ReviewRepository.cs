using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories
{
    public class ReviewRepository : IReviewRepository
    {
        private readonly MovieContext _context;
        public ReviewRepository(MovieContext context)
        {
            _context = context;
        }

        void IReviewRepository.StageReviewAddition(Review review)
        {
            _context.Review.Add(review);
        }

        async Task<IEnumerable<Review>> IReviewRepository.GetAllReviewsAsync()
        {
            return await _context.Review
                            .AsNoTracking()
                            .Include(review => review.Reviewer)
                            .ToListAsync();
        }

        async Task<Review?> IReviewRepository.GetReviewAsync(int reviewId)
        {
            return await _context.Review
                            .Include(review => review.Reviewer)
                            .SingleOrDefaultAsync(review => review.Id == reviewId);
        }

        async Task<IEnumerable<Review>> IReviewRepository.GetReviewsByMovieIdAsync(int movieId)
        {
            return await _context.Review
                            .AsNoTracking()
                            .Include(review => review.Reviewer)
                            .Where(review => review.MovieId == movieId)
                            .OrderBy(review => review.Id)
                            .ToListAsync();
        }

        void IReviewRepository.MarkReviewForDeletion(Review review)
        {
            _context.Review.Remove(review);
        }
    }
   
}
