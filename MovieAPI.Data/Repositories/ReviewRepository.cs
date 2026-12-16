using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Data.Extensions;

using MovieAPI.Core.Errors;

namespace MovieAPI.Data.Repositories;

public class ReviewRepository(MovieContext context) : IReviewRepository
{
    // Shared with movie reads so nested reviews have the same representation.
    internal static readonly Expression<Func<Review, ReviewDTO>> Projection = review => new ReviewDTO
    {
        Id = review.Id,
        ReviewerName = review.Reviewer.Name + " " + review.Reviewer.LastName,
        Comment = review.Comment,
        Rating = (int)review.Rating
    };
    private static readonly Func<Review, ReviewDTO> ToDto = Projection.Compile();

    public async Task<ReviewLookupResult> GetReviewAsync(int reviewId)
    {
        var review = await context.Review.AsNoTracking().Include(r => r.Reviewer)
            .SingleOrDefaultAsync(r => r.Id == reviewId);

        return review switch
        {
            null => new ReviewLookupResult.NotFound(),
            { ArchivedAtUtc: not null } => new ReviewLookupResult.Archived(),
            _ => new ReviewLookupResult.Active(ToDto(review))
        };
    }

    public Task<PagedResult<ReviewDTO>> GetReviewsAsync(PagingParameters paging, int? movieId = null)
    {
        var reviews = context.ActiveReviews.AsNoTracking();
        if (movieId.HasValue)
            reviews = reviews.Where(review => review.MovieId == movieId.Value);

        return reviews.Select(Projection).OrderBy(review => review.Id).ToPagedResultAsync(paging);
    }

    public async Task<Func<ReviewDTO>> StageInsertAsync(int movieId, ReviewCreateDTO request)
    {
        var reviewer = await context.Set<Person>().FindAsync(request.ReviewerId)
            ?? throw new BusinessRuleValidationException(ErrorMessages.ReviewerNotFound, nameof(request.ReviewerId));
        var review = new Review
        {
            MovieId = movieId,
            ReviewerId = reviewer.Id,
            Reviewer = reviewer,
            Comment = request.Comment,
            Rating = (Rating)request.Rating
        };
        context.Review.Add(review);
        return () => ToDto(review);
    }

    public async Task<bool> StageDeleteAsync(int reviewId)
    {
        // An intentional deletion also removes a previously archived rating from the reports.
        var review = await context.Review.FindAsync(reviewId);
        if (review is null) return false;

        context.Review.Remove(review);
        return true;
    }
}
