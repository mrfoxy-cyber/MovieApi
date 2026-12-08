using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace MovieAPI.Data.Repositories
{
    public class ReviewRepository: IReviewRepository
    {
        private readonly MovieContext _context;
        public ReviewRepository(MovieContext context)
        {
            _context = context;
        }

        public void AddReview(Review review)
        {
            _context.Review.Add(review);
        }

        async public Task<IEnumerable<Review>> GetAllReviewsAsync()
        {
            return await _context.Review
                            .Include(review => review.Reviewer)
                            .ToListAsync();
        }

        async public Task<Review?> GetReviewAsync(int reviewId)
        {
            return await _context.Review
                            .Include(review => review.Reviewer)
                            .SingleOrDefaultAsync(review => review.Id == reviewId);
        }

        async public Task<IEnumerable<Review>> GetReviewsByMovieIdAsync(int movieId)
        {
            return await _context.Review
                            .Include(review => review.Reviewer)
                            .Where(review => review.MovieId == movieId)
                            .ToListAsync();
        }

        async public Task RemoveReviewAsync(int reviewId)
        {
            var review = await _context.Review.FindAsync(reviewId);
            if (review != null)
            {
                _context.Review.Remove(review);
            }
        }
    }
   
}
