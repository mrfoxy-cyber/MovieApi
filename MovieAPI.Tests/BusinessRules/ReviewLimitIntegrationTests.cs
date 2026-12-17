using MovieAPI.Contracts.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;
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
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T23")]
    public async Task ArchiveFailureRollsBackReviewInsertAndVisibilityChanges(bool nested)
    {
        var movie = await CreateMovieAsync(reviewCount: 10);
        var extra = await PrepareReviewAsync("r11");
        await Db.Database.ExecuteSqlRawAsync("""
            ALTER PROCEDURE dbo.RefreshActiveReviews @Limits nvarchar(max)
            AS
            BEGIN
                UPDATE dbo.Review SET ArchivedAtUtc = SYSUTCDATETIME();
                THROW 51009, 'Simulated archive failure.', 1;
            END
            """);
        var work = TestPersistence.Work(Db);
        await using var outer = nested ? await Db.Database.BeginTransactionAsync() : null;
        work.Genres.StageInsert("Earlier");
        await work.SaveChangesAsync();
        await work.Reviews.StageInsertAsync(movie.Id,
            new ReviewWrite(extra.ReviewerId, 4));
        var failure = await Assert.ThrowsAsync<SqlException>(work.SaveChangesAsync);
        Assert.Equal(51009, failure.Number);
        Assert.Null(Db.Database.CurrentTransaction);
        Assert.Equal(!nested, await Db.Genre.AnyAsync(g => g.Name == "Earlier"));
        Assert.Equal(10, await Db.Review.CountAsync());
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T17")]
    public async Task ProcedureAppliesSuppliedLimitsAndSharedRefreshPreservesArchiveTimes()
    {
        var first = await CreateMovieAsync(reviewCount: 6);
        var second = await CreateMovieAsync(reviewCount: 6);
        var third = await CreateMovieAsync(reviewCount: 6);
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.MovieMetadata SET [Year] = YEAR(SYSUTCDATETIME()) - 21");
        Assert.Equal(6, await Db.CountReviewsAsync(first.Id));
        var single = $$"""[{"MovieId":{{first.Id}},"ActiveLimit":5}]""";
        await Db.Database.ExecuteSqlInterpolatedAsync($"EXEC dbo.RefreshActiveReviews @Limits = {single}");
        Assert.Equal(5, await Db.CountReviewsAsync(first.Id));
        Assert.Equal(6, await Db.CountReviewsAsync(second.Id));
        var timestamp = await Db.Review.Where(r => r.ArchivedAtUtc != null)
            .Select(r => r.ArchivedAtUtc).SingleAsync();
        var batch = $$"""[{"MovieId":{{first.Id}},"ActiveLimit":5},{"MovieId":{{second.Id}},"ActiveLimit":4}]""";
        await Db.Database.ExecuteSqlInterpolatedAsync($"EXEC dbo.RefreshActiveReviews @Limits = {batch}");
        Assert.Equal(4, await Db.CountReviewsAsync(second.Id));
        Assert.Equal(6, await Db.CountReviewsAsync(third.Id));
        await TestPersistence.Work(Db).RefreshActiveReviewsAsync();
        Assert.Equal(5, await Db.CountReviewsAsync(second.Id));
        Assert.Equal(5, await Db.CountReviewsAsync(third.Id));
        Assert.Equal(timestamp, await Db.Review.Where(r => r.MovieId == first.Id && r.ArchivedAtUtc != null)
            .Select(r => r.ArchivedAtUtc).SingleAsync());
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T18")]
    public async Task BulkDeleteRestoresNewestEligibleReviewsAndRollbackRestoresOriginalState()
    {
        var movie = await CreateMovieAsync(reviewCount: 8);
        var ids = movie.Reviews.Select(r => r.Id).Order().ToArray();
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 4");
        var work = TestPersistence.Work(Db);
        await work.RefreshActiveReviewsAsync();
        await using var tx = await Db.Database.BeginTransactionAsync();
        Db.RemoveRange(movie.Reviews.Where(r => r.Id == ids[0] || r.Id == ids[6] || r.Id == ids[7]).ToList());
        await work.SaveChangesAsync();
        Assert.Equal(ids.Skip(2).Take(4), (await Db.GetReviewsAsync(movie.Id)).Select(r => r.Id).Order());
        await tx.RollbackAsync();
        Assert.Equal(ids.Skip(4), (await Db.GetReviewsAsync(movie.Id)).Select(r => r.Id).Order());
        Assert.Equal(8, await Db.Review.CountAsync());
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T14")]
    public async Task MigrationRanksUndatedReviewsByIdAndPreservesAllRatings()
    {
        var movie = await CreateMovieAsync(reviewCount: 6);
        var seventh = await PrepareReviewAsync("r07");
        var ids = movie.Reviews.Select(r => r.Id).Order().ToArray();

        // Finish EF setup before rolling back to a schema without creation timestamps.
        await Db.Database.MigrateAsync("20261215205255_LimitTextFieldLengths");
        await Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MovieMetadata SET [Year] = {DateTime.UtcNow.Year - 21}");
        await Db.Database.MigrateAsync();
        var work = TestPersistence.Work(Db);
        Assert.Equal(5, (await work.GetBusinessRuleSettingsAsync()).MaxReviewsPerOlderMovie);
        Assert.Equal(ids.Skip(1), (await Db.GetReviewsAsync(movie.Id)).Select(r => r.Id).Order());
        Assert.Equal(6, await Db.Review.CountAsync());
        await Db.InsertReviewAsync(movie.Id, seventh);
        await work.RefreshActiveReviewsAsync();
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
        await TestPersistence.Work(Db).SaveChangesAsync();
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(6, await Db.Review.CountAsync());
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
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
        await TestPersistence.Work(Db).RefreshActiveReviewsAsync();
        Assert.Equal(1, await Db.Review.CountAsync(r => r.MovieId == older.Id && r.ArchivedAtUtc != null));
        var id = twenty.Reviews.First().Id;
        var review = await Db.Review.FindAsync(id);
        review!.MovieId = older.Id;
        await Assert.ThrowsAsync<BusinessRuleConflictException>(TestPersistence.Work(Db).SaveChangesAsync);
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
        var work = TestPersistence.Work(request);
        var tracked = await request.MovieMetadata.SingleAsync();
        tracked.Year = DateTime.UtcNow.Year - 21;
        var input = new ReviewWrite(sixth.ReviewerId, 4);
        await work.Reviews.StageInsertAsync(movie.Id, input);
        await work.SaveChangesAsync();
        Assert.Equal(tracked.Year, await Db.MovieMetadata.Select(m => m.Year).SingleAsync());
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(6, await Db.Review.CountAsync());
        tracked.Year = DateTime.UtcNow.Year - 20;
        await work.Reviews.StageInsertAsync(movie.Id, input);
        await work.SaveChangesAsync();
        Assert.Equal(7, await Db.CountReviewsAsync(movie.Id));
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
        var settings = Db.Entry(await Db.Set<BusinessRuleSettings>().SingleAsync());
        settings.Property(s => s.MaxReviewsPerOlderMovie).CurrentValue = 5;
        await TestPersistence.Work(Db).SaveChangesAsync();
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        settings.Property(s => s.MaxReviewsPerOlderMovie).CurrentValue = 3;
        await TestPersistence.Work(Db).SaveChangesAsync();
        Assert.Equal(3, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(5, await Db.Review.CountAsync());

        Task<ServiceResult<ReviewDTO>> AddAsync(MovieContext context, Review review) =>
            ServiceManager.Create(TestPersistence.Work(context)).Reviews.CreateReviewAsync(movie.Id,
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
        var reviews = ServiceManager.Create(TestPersistence.Work(request)).Reviews;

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
        Assert.IsType<ReviewLookupResult.Archived>(await reviews.GetReviewByIdAsync(oldestId));
        var archived = await Db.Review.AsNoTracking().SingleAsync(r => r.ArchivedAtUtc != null);
        Assert.Equal(oldestId, archived.Id);
        Assert.Equal(TimeSpan.Zero, archived.ArchivedAtUtc!.Value.Offset);
        var reports = TestPersistence.Reports(request);
        var expected = await Db.Review.AverageAsync(r => (double)r.Rating);
        var top = Assert.Single((await reports.GetTopFivePerGenreAsync(new PagingParameters())).Items);
        Assert.Equal(11, top.ReviewCount);
        Assert.Equal(expected, top.AverageRating);
        Assert.Equal(10, top.Movie.Reviews.Count);
        Assert.DoesNotContain(top.Movie.Reviews, review => review.Id == oldestId);
        var genre = Assert.Single((await reports.GetAverageRatingsAsync(new PagingParameters())).Items);
        Assert.Equal(11, genre.ReviewCount);
        Assert.Equal(expected, genre.AverageRating);
        Assert.True((await reviews.DeleteReviewAsync(oldestId)).Value);
        var remaining = await reports.GetMovieWithMostReviewsAsync();
        Assert.Equal(10, remaining!.ReviewCount);
        Assert.Equal(saved.Average(r => (double)r.Rating), remaining.AverageRating);

        static ReviewCreateDTO ToRequest(Review review) => new()
        {
            ReviewerId = review.ReviewerId, Rating = (int)review.Rating, Comment = review.Comment
        };
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T02")]
    public async Task UnitOfWorkKeepsTenActiveWhenCreatingAMovieWithElevenReviews()
    {
        var movie = new MovieFixtures().CreateMovie(reviewCount: 11);
        Db.Add(movie);
        await TestPersistence.Work(Db).SaveChangesAsync();
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(11, await Db.Review.CountAsync());
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T03")]
    public async Task ReconciliationArchivesOldestByTimeAndUnitOfWorkBlocksReactivation()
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
        Assert.Equal(11, await Db.CountReviewsAsync(movie.Id));
        var work = TestPersistence.Work(Db);
        await work.RefreshActiveReviewsAsync();
        Assert.Equal(oldest, await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).SingleAsync());
        var review = await Db.Review.FindAsync(oldest);
        Assert.NotNull(review!.ArchivedAtUtc);
        Db.Entry(review).Property(r => r.ArchivedAtUtc).CurrentValue = null;
        await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Equal(10, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T06")]
    public async Task RefreshReconcilesConcurrentSqlWritersAfterBothCommit()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var firstReview = await PrepareReviewAsync("r10");
        var secondReview = await PrepareReviewAsync("r11");
        await using var second = CreateContext();
        await Db.Database.OpenConnectionAsync();
        await second.Database.OpenConnectionAsync();

        await Task.WhenAll(InsertAsync(Db, firstReview), InsertAsync(second, secondReview));
        Assert.Equal(11, await Db.CountReviewsAsync(movie.Id));
        await TestPersistence.Work(Db).RefreshActiveReviewsAsync();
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
    public async Task RefreshArchivesOneForTwoDirectInsertsWithOneSlotLeft()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var tenth = await PrepareReviewAsync("r10");
        var eleventh = await PrepareReviewAsync("r11");

        await Db.InsertTwoReviewsAsync(movie.Id, tenth, eleventh);
        Assert.Equal(11, await Db.CountReviewsAsync(movie.Id));
        await TestPersistence.Work(Db).RefreshActiveReviewsAsync();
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
        await TestPersistence.Work(Db).RefreshActiveReviewsAsync();
        var archived = await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).ToListAsync();
        Assert.Equal(2, archived.Count);
        Assert.Contains(recent.Reviews.Min(r => r.Id), archived);
        Assert.Contains(older.Reviews.Single().Id, archived);
        Assert.Equal(2, await Db.CountReviewsAsync(recent.Id));
        Assert.Equal(1, await Db.CountReviewsAsync(older.Id));
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T05")]
    public async Task UnitOfWorkCannotMoveAReviewToAFullMovie()
    {
        var fullMovie = await CreateMovieAsync(reviewCount: 10);
        var otherMovie = await CreateMovieAsync(reviewCount: 1);
        var reviewId = otherMovie.Reviews.Single().Id;

        otherMovie.Reviews.Single().MovieId = fullMovie.Id;
        await Assert.ThrowsAsync<BusinessRuleConflictException>(TestPersistence.Work(Db).SaveChangesAsync);
        Assert.Equal(10, await Db.CountReviewsAsync(fullMovie.Id));
        Assert.Equal(otherMovie.Id, await Db.GetReviewMovieIdAsync(reviewId));
    }
}
