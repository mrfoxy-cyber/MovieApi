using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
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

    // Take update locks before counting so two API writers don't both read the last free place.
    public Task<long> CountForInsertAsync(int movieId) =>
        context.Database.SqlQuery<long>($"""
            SELECT COUNT_BIG(*) AS [Value] FROM dbo.Review WITH (UPDLOCK, HOLDLOCK)
            WHERE MovieId = {movieId}
            """).SingleAsync();

    public Task<ReviewDTO?> GetReviewAsync(int reviewId) =>
        context.Review.AsNoTracking().Where(review => review.Id == reviewId)
            .Select(Projection).SingleOrDefaultAsync();

    public Task<PagedResult<ReviewDTO>> GetReviewsAsync(PagingParameters paging, int? movieId = null)
    {
        var reviews = context.Review.AsNoTracking();
        if (movieId.HasValue)
            reviews = reviews.Where(review => review.MovieId == movieId.Value);

        return reviews.Select(Projection).OrderBy(review => review.Id).ToPagedResultAsync(paging);
    }

    public async Task<Func<ReviewDTO>> StageInsertAsync(int movieId, ReviewCreateDTO request)
    {
        var reviewer = await context.Set<Person>().FindAsync(request.ReviewerId)
            ?? throw new InvalidOperationException(ErrorMessages.ReviewerNotFound);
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
        var review = await context.Review.FindAsync(reviewId);
        if (review is null) return false;

        context.Review.Remove(review);
        return true;
    }
}
