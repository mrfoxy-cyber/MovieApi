using System.Data.Common;
using System.Threading.Channels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MovieAPI.BackgroundServices;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class ReviewRefreshTests : DatabaseFixture
{
    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Unit of work")]
    [Trait("TestCase", "BR-003-T24")]
    public async Task SettingsAreReadOnceWhenNeededAndNeverReusedAcrossSaves()
    {
        var commands = new RefreshCommands();
        var options = new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(Db.Database.GetConnectionString()).AddInterceptors(commands).Options;
        await using var request = new MovieContext(options);
        var work = new UnitOfWork(request);
        var year = DateTime.UtcNow.Year;
        var movie = new MovieFixtures().CreateMovie(reviewCount: 6);
        movie.Year = year - 21;
        request.Add(movie);
        await work.SaveChangesAsync();
        commands.AssertRun(enabled: true);
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));

        // A later save in the same scope must pick up a direct settings change.
        await Db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 4, OlderMovieAgeThreshold = 30
            """);
        movie.Year = year - 20;
        await work.SaveChangesAsync();
        commands.AssertRun(enabled: true);
        Assert.Equal(4, await Db.CountReviewsAsync(movie.Id));

        // Only the general limit is attached. The stored threshold is 30, the CLR default is 20.
        var edit = request.Attach(new BusinessRuleSettings { Id = 1 });
        edit.Property(s => s.MaxReviewsPerMovie).CurrentValue = 3;
        movie.Year = year - 21;
        await work.SaveChangesAsync();
        commands.AssertRun(enabled: true);
        Assert.Equal(3, await Db.CountReviewsAsync(movie.Id));

        var review = movie.Reviews.First();
        review.Reviewer.Name = "Updated";
        await work.SaveChangesAsync();
        commands.AssertNoReadsOrRefreshes();

        request.Remove(review);
        await work.SaveChangesAsync();
        commands.AssertRun(enabled: true);
        Assert.Equal(3, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Unit of work")]
    [Trait("TestCase", "BR-003-T22")]
    public async Task OlderLimitCanExceedGeneralLimitAndDirectSqlWaitsForReconciliation()
    {
        var older = await CreateMovieAsync(reviewCount: 11);
        var recent = await CreateMovieAsync(reviewCount: 11);
        older.Year = DateTime.UtcNow.Year - 21;
        recent.Year = DateTime.UtcNow.Year - 20;
        await Db.SaveChangesAsync();
        var work = new UnitOfWork(Db);
        await work.RefreshActiveReviewsAsync();
        Assert.Equal(5, await Db.CountReviewsAsync(older.Id));
        Assert.Equal(10, await Db.CountReviewsAsync(recent.Id));

        var settings = Db.Entry(await Db.Set<BusinessRuleSettings>().SingleAsync());
        settings.Property(s => s.MaxReviewsPerOlderMovie).CurrentValue = 20;
        await work.SaveChangesAsync();
        Assert.Equal(11, await Db.CountReviewsAsync(older.Id));
        Assert.Equal(10, await Db.CountReviewsAsync(recent.Id));
        Assert.False(work.HasPendingChanges());

        await Db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerOlderMovie = 4, AutomaticReviewRefreshEnabled = 0
            """);
        Assert.Equal(11, await Db.CountReviewsAsync(older.Id));
        // A manual refresh still runs while the scheduled worker is paused.
        await work.RefreshActiveReviewsAsync();
        Assert.Equal(4, await Db.CountReviewsAsync(older.Id));
        Assert.Equal(10, await Db.CountReviewsAsync(recent.Id));
    }

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Unit of work")]
    [Trait("TestCase", "BR-003-T19")]
    public async Task ConfiguredAgeUsesStrictBoundaryAndRefreshesEvenWhenWorkerIsDisabled()
    {
        var movie = await CreateMovieAsync(reviewCount: 7);
        var year = DateTime.UtcNow.Year;
        movie.Year = year - 12;
        await Db.SaveChangesAsync();
        var work = new UnitOfWork(Db);
        var original = await work.GetBusinessRuleSettingsAsync();
        Assert.Equal(20, original.OlderMovieAgeThreshold);
        Assert.Equal(10, original.ReviewRefreshIntervalMinutes);
        Assert.True(original.AutomaticReviewRefreshEnabled);

        var settings = Db.Entry(await Db.Set<BusinessRuleSettings>().SingleAsync());
        settings.Property(s => s.OlderMovieAgeThreshold).CurrentValue = 11;
        settings.Property(s => s.ReviewRefreshIntervalMinutes).CurrentValue = 43200;
        settings.Property(s => s.AutomaticReviewRefreshEnabled).CurrentValue = false;
        await work.SaveChangesAsync();
        var changed = await work.GetBusinessRuleSettingsAsync();
        Assert.Equal(5, changed.GetReviewLimit(movie.Year, year));
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        settings.Property(s => s.OlderMovieAgeThreshold).CurrentValue = 12;
        await work.SaveChangesAsync();
        Assert.Equal(10, (await work.GetBusinessRuleSettingsAsync()).GetReviewLimit(movie.Year, year));
        Assert.Equal(7, await Db.CountReviewsAsync(movie.Id));
        var previous = await Db.Set<BusinessRuleSettings>().TemporalAll().SingleAsync(s => s.OlderMovieAgeThreshold == 11);
        Assert.Equal(43200, previous.ReviewRefreshIntervalMinutes);
        Assert.False(previous.AutomaticReviewRefreshEnabled);

        var age = await Assert.ThrowsAsync<SqlException>(() =>
            Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET OlderMovieAgeThreshold = -1"));
        var interval = await Assert.ThrowsAsync<SqlException>(() =>
            Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET ReviewRefreshIntervalMinutes = 0"));
        Assert.Equal(547, age.Number);
        Assert.Equal(547, interval.Number);
    }

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Service integration")]
    [Trait("TestCase", "BR-003-T20")]
    public async Task WorkerWaitsTheConfiguredIntervalAndPicksUpChangesOnItsNextWake()
    {
        var movie = await CreateMovieAsync(reviewCount: 6);
        await SimulateAgingAsync();
        var clock = new TestClock();
        var commands = new RefreshCommands();
        var options = new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(Db.Database.GetConnectionString()).AddInterceptors(commands).Options;
        await using var services = new ServiceCollection()
            .AddScoped(_ => new MovieContext(options))
            .AddScoped<IUnitOfwork, UnitOfWork>().BuildServiceProvider();
        using var worker = new ReviewRefreshService(services.GetRequiredService<IServiceScopeFactory>(),
            clock, NullLogger<ReviewRefreshService>.Instance);
        await worker.StartAsync(CancellationToken.None);
        await clock.ExpectDelayAsync(10);
        commands.AssertRun(enabled: true);
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));

        // The current ten-minute wait finishes before the new schedule takes effect.
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET ReviewRefreshIntervalMinutes = 43200");
        await SimulateAgingAsync();
        Assert.Equal(6, await Db.CountReviewsAsync(movie.Id));
        clock.Wake();
        await clock.ExpectDelayAsync(43200);
        commands.AssertRun(enabled: true);
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));

        await SimulateAgingAsync();
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET AutomaticReviewRefreshEnabled = 0");
        clock.Wake();
        await clock.ExpectDelayAsync(43200);
        commands.AssertRun(enabled: false);
        Assert.Equal(6, await Db.CountReviewsAsync(movie.Id));
        await Db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.BusinessRuleSettings SET AutomaticReviewRefreshEnabled = 1, ReviewRefreshIntervalMinutes = 15
            """);
        clock.Wake();
        await clock.ExpectDelayAsync(15);
        commands.AssertRun(enabled: true);
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        await worker.StopAsync(CancellationToken.None);

        // Direct SQL can leave stale visibility until the next scheduled refresh.
        Task SimulateAgingAsync() => Db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.Review SET ArchivedAtUtc = NULL;
            UPDATE dbo.MovieMetadata SET [Year] = YEAR(SYSUTCDATETIME()) - 21;
            """);
    }

    // Intercept only the context under test. Check one save or scheduled run at a time.
    private sealed class RefreshCommands : DbCommandInterceptor
    {
        private readonly List<DbTransaction?> settingsReads = [];
        private readonly List<DbTransaction?> refreshes = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            // EF reads ValidFromUtc and ValidToUtc in the settings UPDATE batch.
            // Count separate settings queries, excluding those generated timestamps.
            if (eventData.CommandSource != CommandSource.SaveChanges &&
                command.CommandText.Contains("FROM [BusinessRuleSettings]"))
                settingsReads.Add(command.Transaction);
            if (command.CommandText.Contains("dbo.RefreshActiveReviews")) refreshes.Add(command.Transaction);
            return ValueTask.FromResult(result);
        }

        public void AssertNoReadsOrRefreshes()
        {
            Assert.Empty(settingsReads);
            Assert.Empty(refreshes);
        }

        public void AssertRun(bool enabled)
        {
            var transaction = Assert.Single(settingsReads);
            Assert.NotNull(transaction);
            if (enabled) Assert.Same(transaction, Assert.Single(refreshes));
            else Assert.Empty(refreshes);
            settingsReads.Clear();
            refreshes.Clear();
        }
    }

    // Inspect the actual delay requested by the worker, then fire that timer on demand.
    private sealed class TestClock : TimeProvider
    {
        private readonly Channel<(ITimer Timer, TimeSpan Delay)> delays =
            Channel.CreateUnbounded<(ITimer, TimeSpan)>();
        private ITimer? pending;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = System.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            delays.Writer.TryWrite((timer, dueTime));
            return timer;
        }

        public async Task ExpectDelayAsync(int minutes)
        {
            var next = await delays.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(TimeSpan.FromMinutes(minutes), next.Delay);
            pending = next.Timer;
        }

        public void Wake() => pending!.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }
}
