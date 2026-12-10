using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Data.Extensions;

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

        public Task<PagedResult<Review>> GetReviewsAsync(PagingParameters paging, int? movieId = null)
        {
            var reviews = _context.Review.AsNoTracking();
            if (movieId.HasValue)
            {
                reviews = reviews.Where(review => review.MovieId == movieId.Value);
            }

            return reviews.Include(review => review.Reviewer)
                .OrderBy(review => review.Id)
                .ToPagedResultAsync(paging);
        }

        async Task<Review?> IReviewRepository.GetReviewAsync(int reviewId)
        {
            return await _context.Review
                            .Include(review => review.Reviewer)
                            .SingleOrDefaultAsync(review => review.Id == reviewId);
        }

        void IReviewRepository.MarkReviewForDeletion(Review review)
        {
            _context.Review.Remove(review);
        }
    }
   
}
