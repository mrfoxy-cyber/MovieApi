using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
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
    public async Task MigrationKeepsLegacyReviewsUntilTheNextInsertArchivesTheOldest()
    {
        var movie = await CreateMovieAsync(reviewCount: 6);
        var seventh = await PrepareReviewAsync("r07");
        var ids = movie.Reviews.Select(r => r.Id).Order().ToArray();

        // Finish EF setup before rolling back to a schema without creation timestamps.
        await Db.Database.MigrateAsync("20261215205255_LimitTextFieldLengths");
        await Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MovieMetadata SET [Year] = {DateTime.UtcNow.Year - 21}");
        await Db.Database.MigrateAsync();
        var work = new UnitOfWork(Db);
        Assert.Equal(5, (await work.GetBusinessRuleSettingsAsync()).MaxReviewsPerOlderMovie);
        Assert.Equal(ids, (await Db.GetReviewsAsync(movie.Id)).Select(r => r.Id).Order());
        await Db.InsertReviewAsync(movie.Id, seventh);
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(ids.Take(2), await Db.Review.Where(r => r.ArchivedAtUtc != null)
            .OrderBy(r => r.Id).Select(r => r.Id).ToArrayAsync());
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T15")]
    public async Task NewOlderMovieKeepsFiveOfSixPendingReviewsActive()
    {
        var movie = new MovieFixtures().CreateMovie(reviewCount: 6);
        movie.Year = DateTime.UtcNow.Year - 21;
        Db.Add(movie);
        await new UnitOfWork(Db).SaveChangesAsync();
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(6, await Db.Review.CountAsync());
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T11")]
    public async Task ExactlyTwentyAllowsSixButOlderMoviesArchiveAndRejectTransfers()
    {
        var twenty = await CreateMovieAsync(reviewCount: 5);
        var older = await CreateMovieAsync(reviewCount: 5);
        twenty.Year = DateTime.UtcNow.Year - 20;
        older.Year = twenty.Year - 1;
        await Db.SaveChangesAsync();
        var sixth = await PrepareReviewAsync("r06");
        await Db.InsertReviewAsync(twenty.Id, sixth);
        await Db.InsertReviewAsync(older.Id, sixth);
        Assert.Equal(1, await Db.Review.CountAsync(r => r.MovieId == older.Id && r.ArchivedAtUtc != null));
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
    public async Task YearCorrectionAndReviewInOneSaveUseTheFinalAge()
    {
        var movie = await CreateMovieAsync(reviewCount: 5);
        var sixth = await PrepareReviewAsync("r06");
        await using var request = CreateContext();
        var work = new UnitOfWork(request);
        var tracked = await request.MovieMetadata.SingleAsync();
        tracked.Year = DateTime.UtcNow.Year - 21;
        var input = new ReviewCreateDTO { ReviewerId = sixth.ReviewerId, Rating = 4 };
        await work.Reviews.StageInsertAsync(movie.Id, input);
        await work.SaveChangesAsync();
        Assert.Equal(tracked.Year, await Db.MovieMetadata.Select(m => m.Year).SingleAsync());
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(6, await Db.Review.CountAsync());
        tracked.Year = DateTime.UtcNow.Year - 20;
        await work.Reviews.StageInsertAsync(movie.Id, input);
        await work.SaveChangesAsync();
        Assert.Equal(6, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T13")]
    public async Task ConcurrentOlderMovieReviewsKeepBothNewRatingsAndArchiveOne()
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
        Assert.All(results, r => Assert.True(r.IsSuccess, r.Message));
        var active = await Db.GetReviewsAsync(movie.Id);
        Assert.Equal(4, active.Count);
        Assert.All(results, r => Assert.Contains(active, saved => saved.Id == r.Value!.Id));
        Assert.Equal(1, await Db.Review.CountAsync(r => r.ArchivedAtUtc != null));
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerOlderMovie = 5");
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerOlderMovie = 4");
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
    public async Task ServiceArchivesOldestOnEleventhAndReportsIncludeItsRating()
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

        var oldestId = movie.Reviews.Min(r => r.Id);
        await Db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.Review SET Rating = 1, CreatedAtUtc = NULL WHERE Id = {oldestId}");
        var result = await reviews.CreateReviewAsync(movie.Id, ToRequest(eleventh));
        Assert.True(result.IsSuccess, result.Message);
        var saved = await Db.GetReviewsAsync(movie.Id);
        Assert.Equal(10, saved.Count);
        var added = Assert.Single(saved, review => review.Id == accepted.Value.Id);
        Assert.Equal((tenth.ReviewerId, tenth.Rating, tenth.Comment), (added.ReviewerId, added.Rating, added.Comment));
        Assert.Contains(saved, review => review.Id == result.Value!.Id);
        Assert.Null(await reviews.GetReviewByIdAsync(oldestId));
        var archived = await Db.Review.AsNoTracking().SingleAsync(r => r.ArchivedAtUtc != null);
        Assert.Equal(oldestId, archived.Id);
        Assert.Equal(TimeSpan.Zero, archived.ArchivedAtUtc!.Value.Offset);
        var reports = new ReportRepository(request);
        var expected = await Db.Review.AverageAsync(r => (double)r.Rating);
        var top = Assert.Single((await reports.GetTopFivePerGenreAsync(new PagingParameters())).Items);
        Assert.Equal(11, top.ReviewCount);
        Assert.Equal(expected, top.AverageRating);
        Assert.Equal(10, top.Movie.Reviews.Count);
        Assert.DoesNotContain(top.Movie.Reviews, review => review.Id == oldestId);
        var genre = Assert.Single((await reports.GetAverageRatingsAsync(new PagingParameters())).Items);
        Assert.Equal(11, genre.ReviewCount);
        Assert.Equal(expected, genre.AverageRating);
        Assert.True(await reviews.DeleteReviewAsync(oldestId));
        var remaining = await reports.GetMovieWithMostReviewsAsync();
        Assert.Equal(10, remaining!.ReviewCount);
        Assert.Equal(saved.Average(r => (double)r.Rating), remaining.AverageRating);

        static ReviewCreateDTO ToRequest(Review review) => new()
        {
            ReviewerId = review.ReviewerId, Rating = (int)review.Rating, Comment = review.Comment
        };
    }

    [Fact]
    [Trait("TestType", "EF write")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T02")]
    public async Task DatabaseKeepsTenActiveWhenCreatingAMovieWithElevenReviews()
    {
        var movie = await CreateMovieAsync(reviewCount: 11);
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(11, await Db.Review.CountAsync());
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T03")]
    public async Task DirectSqlArchivesOldestByTimeAndBlocksReactivation()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var tenth = await PrepareReviewAsync("r10");
        var eleventh = await PrepareReviewAsync("r11");

        await Db.InsertReviewAsync(movie.Id, tenth);
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));

        var oldest = movie.Reviews.Max(r => r.Id);
        await Db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.Review SET CreatedAtUtc = '2000-01-01' WHERE Id = {oldest}");
        await Db.InsertReviewAsync(movie.Id, eleventh);
        Assert.Equal(oldest, await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).SingleAsync());
        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.Review SET ArchivedAtUtc = NULL WHERE Id = {oldest}"));

        Assert.Equal(ReviewLimitError, error.Number);
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T06")]
    public async Task ConcurrentSqlWritersKeepOnlyTenActiveAfterBothCommit()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var firstReview = await PrepareReviewAsync("r10");
        var secondReview = await PrepareReviewAsync("r11");
        await using var second = CreateContext();
        await Db.Database.OpenConnectionAsync();
        await second.Database.OpenConnectionAsync();

        await Task.WhenAll(InsertAsync(Db, firstReview), InsertAsync(second, secondReview));
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(11, await Db.Review.CountAsync());
        Assert.Equal(movie.Reviews.Min(r => r.Id),
            await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).SingleAsync());

        async Task InsertAsync(MovieContext db, Review review)
        {
            try { await db.InsertReviewAsync(movie.Id, review); }
            catch (SqlException error) when (error.Number == 1205)
            {
                // A direct SQL writer retries its own rolled-back statement after a deadlock.
                await db.InsertReviewAsync(movie.Id, review);
            }
        }
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T04")]
    public async Task DirectSqlArchivesOneForTwoInsertsWithOneSlotLeft()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var tenth = await PrepareReviewAsync("r10");
        var eleventh = await PrepareReviewAsync("r11");

        await Db.InsertTwoReviewsAsync(movie.Id, tenth, eleventh);
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(11, await Db.Review.CountAsync());
        Assert.Equal(movie.Reviews.Min(r => r.Id),
            await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).SingleAsync());
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T16")]
    public async Task OneStatementRanksEachMovieIndependentlyAndBreaksTiesById()
    {
        var recent = await CreateMovieAsync(reviewCount: 2);
        var older = await CreateMovieAsync(reviewCount: 1);
        older.Year = DateTime.UtcNow.Year - 21;
        await Db.SaveChangesAsync();
        await Db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 2, MaxReviewsPerOlderMovie = 1;
            UPDATE dbo.Review SET CreatedAtUtc = '2000-01-01';
            """);
        var reviewer = await PrepareReviewAsync("r03");
        await Db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.Review (MovieId, ReviewerId, Rating, CreatedAtUtc)
            VALUES ({recent.Id}, {reviewer.ReviewerId}, 5, '2000-01-01'),
                   ({older.Id}, {reviewer.ReviewerId}, 4, '2000-01-01');
            """);
        var archived = await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).ToListAsync();
        Assert.Equal(2, archived.Count);
        Assert.Contains(recent.Reviews.Min(r => r.Id), archived);
        Assert.Contains(older.Reviews.Single().Id, archived);
        Assert.Equal(2, await Db.CountReviewsAsync(recent.Id));
        Assert.Equal(1, await Db.CountReviewsAsync(older.Id));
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
