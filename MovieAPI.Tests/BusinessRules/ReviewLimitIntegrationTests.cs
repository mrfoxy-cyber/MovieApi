using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using MovieAPI.Services;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class ReviewLimitIntegrationTests : DatabaseFixture
{
    private const int ReviewLimitError = 51003;

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T14")]
    public async Task MigrationPreservesExcessReviewsAndBlocksFurtherInserts()
    {
        var movie = await CreateMovieAsync(reviewCount: 6);
        movie.Year = DateTime.UtcNow.Year - 21;
        await Db.SaveChangesAsync();
        var seventh = await PrepareReviewAsync("r07");
        var ids = movie.Reviews.Select(r => r.Id).Order().ToArray();

        // Finish EF setup before rolling back to a schema without creation timestamps.
        await Db.Database.MigrateAsync("20261215205255_LimitTextFieldLengths");
        await Db.Database.MigrateAsync();
        var work = new UnitOfWork(Db);
        Assert.Equal(5, (await work.GetBusinessRuleSettingsAsync()).MaxReviewsPerOlderMovie);
        var failed = await Assert.ThrowsAsync<SqlException>(() => Db.InsertReviewAsync(movie.Id, seventh));
        Assert.Equal(ReviewLimitError, failed.Number);
        Assert.Equal(ids, (await Db.GetReviewsAsync(movie.Id)).Select(r => r.Id).Order());
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T15")]
    public async Task NewOlderMovieCannotBringSixPendingReviews()
    {
        var movie = new MovieFixtures().CreateMovie(reviewCount: 6);
        movie.Year = DateTime.UtcNow.Year - 21;
        Db.Add(movie);
        var failed = await Assert.ThrowsAsync<BusinessRuleConflictException>(new UnitOfWork(Db).SaveChangesAsync);
        Assert.Null(failed.InnerException);
        Assert.Equal(ErrorMessages.MovieReviewLimitReached(5), failed.Message);
        Assert.False(await Db.MovieMetadata.AnyAsync());
        Assert.False(await Db.Review.AnyAsync());
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T11")]
    public async Task ExactlyTwentyAllowsSixButOlderMoviesRejectInsertsAndTransfers()
    {
        var twenty = await CreateMovieAsync(reviewCount: 5);
        var older = await CreateMovieAsync(reviewCount: 5);
        twenty.Year = DateTime.UtcNow.Year - 20;
        older.Year = twenty.Year - 1;
        await Db.SaveChangesAsync();
        var sixth = await PrepareReviewAsync("r06");
        await Db.InsertReviewAsync(twenty.Id, sixth);
        var insert = await Assert.ThrowsAsync<SqlException>(() => Db.InsertReviewAsync(older.Id, sixth));
        Assert.Equal(ReviewLimitError, insert.Number);
        var id = twenty.Reviews.First().Id;
        var move = await Assert.ThrowsAsync<SqlException>(() => Db.MoveReviewAsync(id, older.Id));
        Assert.Equal(ReviewLimitError, move.Number);
        Assert.Equal(6, await Db.CountReviewsAsync(twenty.Id));
        Assert.Equal(5, await Db.CountReviewsAsync(older.Id));
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T12")]
    public async Task BeforeSaveChecksTheProposedYearAndAllPendingReviews()
    {
        var movie = await CreateMovieAsync(reviewCount: 5);
        var sixth = await PrepareReviewAsync("r06");
        await using var request = CreateContext();
        var work = new UnitOfWork(request);
        var tracked = await request.MovieMetadata.SingleAsync();
        tracked.Year = DateTime.UtcNow.Year - 21;
        var input = new ReviewCreateDTO { ReviewerId = sixth.ReviewerId, Rating = 4 };
        await work.Reviews.StageInsertAsync(movie.Id, input);
        var failed = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Null(failed.InnerException);
        Assert.Equal(ErrorMessages.MovieReviewLimitReached(5), failed.Message);
        Assert.Equal(movie.Year, await Db.MovieMetadata.Select(m => m.Year).SingleAsync());
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        tracked = await request.MovieMetadata.SingleAsync();
        tracked.Year = DateTime.UtcNow.Year - 20;
        await work.Reviews.StageInsertAsync(movie.Id, input);
        await work.SaveChangesAsync();
        Assert.Equal(6, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T13")]
    public async Task OnlyOneServiceCanClaimTheLastConfiguredOlderMovieSlot()
    {
        var movie = await CreateMovieAsync(reviewCount: 3);
        movie.Year = DateTime.UtcNow.Year - 21;
        await Db.SaveChangesAsync();
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerOlderMovie = 4");
        var a = await PrepareReviewAsync("r04");
        var b = await PrepareReviewAsync("r05");
        await using var first = CreateContext();
        await using var second = CreateContext();
        var results = await Task.WhenAll(AddAsync(first, a), AddAsync(second, b));
        Assert.Single(results, r => r.IsSuccess);
        Assert.Equal(ErrorMessages.MovieReviewLimitReached(4), Assert.Single(results, r => !r.IsSuccess).Message);
        Assert.Equal(4, await Db.CountReviewsAsync(movie.Id));
        var insert = await Assert.ThrowsAsync<SqlException>(() => Db.InsertReviewAsync(movie.Id, b));
        Assert.Equal(ReviewLimitError, insert.Number);
        var lower = await Assert.ThrowsAsync<SqlException>(() => Db.Database.ExecuteSqlRawAsync(
            "UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerOlderMovie = 3"));
        Assert.Equal(ReviewLimitError, lower.Number);

        Task<ServiceResult<ReviewDTO>> AddAsync(MovieContext context, Review review) =>
            ServiceManager.Create(new UnitOfWork(context)).Reviews.CreateReviewAsync(movie.Id,
                new ReviewCreateDTO { ReviewerId = review.ReviewerId, Rating = 5 });
    }

    [Fact]
    [Trait("TestType", "Service integration")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T01")]
    public async Task ServiceSavesTheTenthReviewAndRejectsTheEleventh()
    {
        var movie = await CreateMovieAsync(movieKey: "m01", reviewCount: 9);
        var tenth = await PrepareReviewAsync("r10");
        var eleventh = await PrepareReviewAsync("r11");
        await using var request = CreateContext();
        var reviews = ServiceManager.Create(new UnitOfWork(request)).Reviews;

        var accepted = await reviews.CreateReviewAsync(movie.Id, ToRequest(tenth));
        Assert.True(accepted.IsSuccess, accepted.Message);
        Assert.NotNull(accepted.Value);
        Assert.Equal($"{tenth.Reviewer.Name} {tenth.Reviewer.LastName}", accepted.Value.ReviewerName);
        Assert.Equal(tenth.Comment, accepted.Value.Comment);

        var rejected = await reviews.CreateReviewAsync(movie.Id, ToRequest(eleventh));
        Assert.Equal(ServiceError.Conflict, rejected.Error);
        Assert.Equal(ErrorMessages.MovieReviewLimitReached(10), rejected.Message);
        var saved = await Db.GetReviewsAsync(movie.Id);
        Assert.Equal(10, saved.Count);
        var added = Assert.Single(saved, review => review.Id == accepted.Value.Id);
        Assert.Equal((tenth.ReviewerId, tenth.Rating, tenth.Comment), (added.ReviewerId, added.Rating, added.Comment));
        Assert.DoesNotContain(saved, review => review.ReviewerId == eleventh.ReviewerId);

        static ReviewCreateDTO ToRequest(Review review) => new()
        {
            ReviewerId = review.ReviewerId, Rating = (int)review.Rating, Comment = review.Comment
        };
    }

    [Fact]
    [Trait("TestType", "EF write")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T02")]
    public async Task DatabaseRejectsCreatingAMovieWithElevenReviews()
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            CreateMovieAsync(reviewCount: 11));

        var sqlError = Assert.IsType<SqlException>(error.GetBaseException());
        Assert.Equal(ReviewLimitError, sqlError.Number);
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T03")]
    public async Task DirectSqlAllowsTenthReviewAndRejectsEleventh()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var tenth = await PrepareReviewAsync("r10");
        var eleventh = await PrepareReviewAsync("r11");

        await Db.InsertReviewAsync(movie.Id, tenth);
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.InsertReviewAsync(movie.Id, eleventh));

        Assert.Equal(ReviewLimitError, error.Number);
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T06")]
    public async Task TwoConnectionsCannotBothAddTheTenthReview()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var firstReview = await PrepareReviewAsync("r10");
        var secondReview = await PrepareReviewAsync("r11");
        await using var second = CreateContext();
        await Db.Database.OpenConnectionAsync();
        await second.Database.OpenConnectionAsync();

        var results = await Task.WhenAll(
            TryInsertAsync(Db, firstReview),
            TryInsertAsync(second, secondReview));

        Assert.Single(results, saved => saved);
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));

        async Task<bool> TryInsertAsync(MovieContext db, Review review)
        {
            try
            {
                await db.InsertReviewAsync(movie.Id, review);
                return true;
            }
            catch (SqlException error) when (error.Number is ReviewLimitError or 1205)
            {
                // SQL Server may roll back a competing writer as a deadlock victim.
                return false;
            }
        }
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T04")]
    public async Task DirectSqlRejectsTheEntireBatchIfItWouldExceedTen()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var tenth = await PrepareReviewAsync("r10");
        var eleventh = await PrepareReviewAsync("r11");

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.InsertTwoReviewsAsync(movie.Id, tenth, eleventh));

        Assert.Equal(ReviewLimitError, error.Number);
        Assert.Equal(9, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T05")]
    public async Task DirectSqlCannotMoveAReviewToAFullMovie()
    {
        var fullMovie = await CreateMovieAsync(reviewCount: 10);
        var otherMovie = await CreateMovieAsync(reviewCount: 1);
        var reviewId = otherMovie.Reviews.Single().Id;

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.MoveReviewAsync(reviewId, fullMovie.Id));

        Assert.Equal(ReviewLimitError, error.Number);
        Assert.Equal(10, await Db.CountReviewsAsync(fullMovie.Id));
        Assert.Equal(otherMovie.Id, await Db.GetReviewMovieIdAsync(reviewId));
    }
}
