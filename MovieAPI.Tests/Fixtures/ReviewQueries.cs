using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;
using MovieAPI.Data;

namespace MovieAPI.Tests.Fixtures;

internal static class ReviewQueries
{
    private static string Sql(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sql", "Reviews", file));

    private static SqlParameter[] ReviewParameters(Review review, string prefix = "") =>
    [
        new($"@{prefix}ReviewerId", review.Reviewer.Id),
        new($"@{prefix}Rating", (int)review.Rating),
        new($"@{prefix}Comment", (object?)review.Comment ?? DBNull.Value)
    ];

    public static Task InsertReviewAsync(this MovieContext db, int movieId, Review review) =>
        db.Database.ExecuteSqlRawAsync(Sql("InsertReview.sql"),
            [new SqlParameter("@MovieId", movieId), .. ReviewParameters(review)]);

    public static Task InsertTwoReviewsAsync(this MovieContext db, int movieId, Review first, Review second) =>
        db.Database.ExecuteSqlRawAsync(Sql("InsertTwoReviews.sql"),
        [
            new SqlParameter("@MovieId", movieId),
            .. ReviewParameters(first, "First"),
            .. ReviewParameters(second, "Second")
        ]);

    public static Task<List<Review>> GetReviewsAsync(this MovieContext db, int movieId) =>
        db.Review.FromSqlRaw(Sql("GetReviews.sql"), new SqlParameter("@MovieId", movieId))
            .AsNoTracking().Include(review => review.Reviewer).ToListAsync();

    public static Task MoveReviewAsync(this MovieContext db, int reviewId, int movieId) =>
        db.Database.ExecuteSqlRawAsync(Sql("MoveReview.sql"),
            new SqlParameter("@ReviewId", reviewId), new SqlParameter("@MovieId", movieId));

    public static Task<int> CountReviewsAsync(this MovieContext db, int movieId) =>
        db.Database.SqlQueryRaw<int>(Sql("CountReviews.sql"), new SqlParameter("@MovieId", movieId))
            .SingleAsync();

    public static Task<int> GetReviewMovieIdAsync(this MovieContext db, int reviewId) =>
        db.Database.SqlQueryRaw<int>(Sql("GetReviewMovieId.sql"), new SqlParameter("@ReviewId", reviewId))
            .SingleAsync();
}
