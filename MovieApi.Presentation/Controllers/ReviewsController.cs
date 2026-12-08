namespace MovieAPI.Controllers
{
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.EntityFrameworkCore;
    using MovieAPI.Core.DomainContracts;
    using MovieAPI.Data;
    using MovieAPI.Data.Repositories;
    using MovieAPI.Core.DTOs;
    using MovieAPI.Core.Models;

    [Route("api/[controller]")]
    [ApiController]
    public class ReviewsController(MovieContext context) : ControllerBase
    {
        // Both repositories share the injected context. Unit of Work will group them later.
        private readonly IReviewRepository _reviewRepository = new ReviewRepository(context);
        private readonly IMovieRepository _movieRepository = new MovieRepository(context);

        // GET /api/movies/5/reviews returns the reviews for movie 5.
        [HttpGet("/api/movies/{movieId:int}/reviews")]
        public async Task<ActionResult<IEnumerable<ReviewDTO>>> GetReviews(int movieId)
        {
            var reviews = await context.Movie
                .Where(movie => movie.Id == movieId)
                .Select(movie => movie.Reviews
                    .OrderBy(review => review.Id)
                    .Select(review => new ReviewDTO
                    {
                        Id = review.Id,
                        ReviewerName = review.Reviewer.Name + " " + review.Reviewer.LastName,
                        Comment = review.Comment,
                        Rating = (int)review.Rating
                    }).ToList())
                .SingleOrDefaultAsync();

            if (reviews is null)
            {
                return NotFound();
            }

            return Ok(reviews);
        }

        // POST /api/movies/5/reviews adds a review to movie 5.
        [HttpPost("/api/movies/{movieId:int}/reviews")]
        public async Task<ActionResult<ReviewDTO>> PostReview(int movieId, ReviewCreateDTO request)
        {
            if (!await _movieRepository.AnyAsync(movieId))
            {
                return NotFound();
            }

            var reviewer = await context.Set<Person>().FindAsync(request.ReviewerId);
            if (reviewer is null)
            {
                ModelState.AddModelError(nameof(request.ReviewerId), "The reviewer does not exist.");
                return ValidationProblem(ModelState);
            }

            var review = new Review
            {
                MovieId = movieId,
                Reviewer = reviewer,
                Comment = request.Comment,
                Rating = (Rating)request.Rating
            };

            _reviewRepository.StageReviewAddition(review);
            await context.SaveChangesAsync();

            return CreatedAtAction(nameof(DeleteReview), new { id = review.Id }, new ReviewDTO
            {
                Id = review.Id,
                ReviewerName = $"{reviewer.Name} {reviewer.LastName}",
                Comment = review.Comment,
                Rating = (int)review.Rating
            });
        }

        // DELETE /api/reviews/5 removes review 5.
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteReview(int id)
        {
            var review = await _reviewRepository.GetReviewAsync(id);

            if (review is null)
            {
                return NotFound();
            }

            _reviewRepository.MarkReviewForDeletion(review);
            await context.SaveChangesAsync();

            return NoContent();
        }
    }
}
