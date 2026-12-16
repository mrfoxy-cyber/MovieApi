using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Repositories;

[CriticalAsserts]
[Trait("Priority", "Normal")]
[Trait("Category", "Integration")]
public class CreationTimestampTests : DatabaseFixture
{
    [Fact]
    [Trait("TestType", "EF write")]
    public async Task DatabaseStampsNewEntitiesAndActorLinksAndEditsKeepTheOriginalTime()
    {
        var before = await DatabaseUtcNowAsync();
        var movie = await CreateMovieAsync(reviewCount: 1, movieKey: "m01");
        var after = await DatabaseUtcNowAsync();

        Assert.NotEmpty(movie.Actors);
        foreach (var entry in Db.ChangeTracker.Entries())
        {
            var created = Assert.IsType<DateTimeOffset>(
                entry.Property(nameof(TimestampedEntity.CreatedAtUtc)).CurrentValue);
            Assert.Equal(TimeSpan.Zero, created.Offset);
            Assert.InRange(created, before, after);
        }

        var review = Assert.Single(movie.Reviews);
        var original = review.CreatedAtUtc;
        review.Comment = "Edited";
        Db.Entry(review).Property(r => r.CreatedAtUtc).CurrentValue = DateTimeOffset.UnixEpoch;
        await Db.SaveChangesAsync();

        var saved = await Db.Review.AsNoTracking().SingleAsync();
        Assert.Equal("Edited", saved.Comment);
        Assert.Equal(original, saved.CreatedAtUtc);
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    public async Task MigrationLeavesHistoricalDatesUnknownAndStampsNewSqlInserts()
    {
        var movie = await CreateMovieAsync();
        var historical = await PrepareReviewAsync("r01");
        var recent = await PrepareReviewAsync("r02");
        await Db.Database.MigrateAsync("20261216102156_LimitReviewsForOlderMovies");
        await Db.InsertReviewAsync(movie.Id, historical);
        await Db.Database.MigrateAsync();

        var before = await DatabaseUtcNowAsync();
        await Db.InsertReviewAsync(movie.Id, recent);
        var after = await DatabaseUtcNowAsync();
        var reviews = await Db.Review.OrderBy(r => r.Id).ToListAsync();
        Assert.Equal(2, reviews.Count);
        Assert.Null(reviews[0].CreatedAtUtc);
        var created = reviews[1].CreatedAtUtc;
        Assert.NotNull(created);
        Assert.Equal(TimeSpan.Zero, created.Value.Offset);
        Assert.InRange(created.Value, before, after);
    }

    private Task<DateTimeOffset> DatabaseUtcNowAsync() =>
        Db.Database.SqlQueryRaw<DateTimeOffset>(
            "SELECT TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS [Value]").SingleAsync();
}
