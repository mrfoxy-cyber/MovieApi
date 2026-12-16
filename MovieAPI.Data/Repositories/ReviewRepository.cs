using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Data.Extensions;

using MovieAPI.Core.Errors;

namespace MovieAPI.Data.Repositories;

/// <summary>Separates the reviews readers can see from the full rating history retained for reports.</summary>
/// <remarks>
/// The active limit can change when a film ages or a review is deleted. Keeping archived rows
/// lets a later refresh restore them and preserves historical averages. Each query chooses its
/// scope explicitly so an archive filter cannot silently change report totals.
/// </remarks>
public class ReviewRepository(MovieContext context) : IReviewRepository
{
    /// <summary>Use the same projection for review pages, movie details and saved reviews. The name comes from the current person record.</summary>
    internal static readonly Expression<Func<Review, ReviewDTO>> Projection = review => new ReviewDTO
    {
        Id = review.Id,
        ReviewerName = review.Reviewer.Name + " " + review.Reviewer.LastName,
        Comment = review.Comment,
        Rating = (int)review.Rating
    };
    private static readonly Func<Review, ReviewDTO> ToDto = Projection.Compile();

    /// <summary>Look in the full history so a caller can distinguish an archived ID from an unknown one.</summary>
    /// <remarks>The query includes the reviewer in one trip. Only an active result carries the review content back to the controller.</remarks>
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

    /// <summary>Apply visibility and the optional movie filter before counting and paging.</summary>
    /// <remarks>Recency decides which reviews are active. ID order gives those visible rows a stable order for paging.</remarks>
    public Task<PagedResult<ReviewDTO>> GetReviewsAsync(PagingParameters paging, int? movieId = null)
    {
        var reviews = context.ActiveReviews.AsNoTracking();
        if (movieId.HasValue)
            reviews = reviews.Where(review => review.MovieId == movieId.Value);

        return reviews.Select(Projection).OrderBy(review => review.Id).ToPagedResultAsync(paging);
    }

    /// <summary>Link the review to an existing tracked person so saving a review cannot create a second reviewer.</summary>
    /// <returns>A factory that reads the generated review ID and the linked person's name after the save.</returns>
    public async Task<Func<ReviewDTO>> StageInsertAsync(int movieId, ReviewWrite request)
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

    /// <summary>Allow explicit deletion of active and archived rows. Both contribute to report totals until removed.</summary>
    public async Task<bool> StageDeleteAsync(int reviewId)
    {
        var review = await context.Review.FindAsync(reviewId);
        if (review is null) return false;

        context.Review.Remove(review);
        return true;
    }
}
