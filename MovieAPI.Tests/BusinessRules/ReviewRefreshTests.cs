using MovieAPI.Services.BusinessRules;
using System.Data.Common;
using System.Threading.Channels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MovieAPI.BackgroundServices;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Services;
using MovieAPI.Tests.Fixtures;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class ReviewRefreshTests : DatabaseFixture
{
    private MovieContext CreateMeasuredContext(RefreshCommands commands) =>
        new(new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(Db.Database.GetConnectionString()).AddInterceptors(commands).Options);

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Service integration")]
    [Trait("TestCase", "BR-003-T25")]
    public async Task MovieReadsAndTitleEditsSkipSettingsUntilYearCorrectionNeedsARefresh()
    {
        var movie = await CreateMovieAsync(reviewCount: 6);
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 4");
        var commands = new RefreshCommands();
        await using var request = CreateMeasuredContext(commands);
        var work = TestPersistence.Work(request);
        var movies = ServiceManager.Create(work).Movies;

        var lookup = await movies.GetMovieByIdAsync(movie.Id);
        Assert.Equal(6, lookup!.Reviews.Count);
        Assert.Null(lookup.ReviewLimitNotice);
        commands.AssertNoReadsOrRefreshes();

        var title = new MoviePatch { Title = new("Changed title") };
        var result = await movies.PatchMovieAsync(movie.Id, title);
        Assert.True(result.IsSuccess, result.Message);
        Assert.Null(result.Value!.ReviewLimitNotice);
        commands.AssertNoReadsOrRefreshes();

        // The year correction reuses the settings read inside this transaction.
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 7");
        await work.ExecuteInTransactionAsync(async () =>
        {
            var rename = new MoviePatch { Title = new("Final title") };
            var renamed = await movies.PatchMovieAsync(movie.Id, rename);
            Assert.True(renamed.IsSuccess, renamed.Message);
            Assert.Null(renamed.Value!.ReviewLimitNotice);
            commands.AssertNoReadsOrRefreshes();
            Assert.Equal(7, (await work.GetBusinessRuleSettingsAsync()).MaxReviewsPerMovie);

            var year = new MoviePatch { Year = new(DateTime.UtcNow.Year - 21) };
            var corrected = await movies.PatchMovieAsync(movie.Id, year);
            Assert.True(corrected.IsSuccess, corrected.Message);
            Assert.Equal(ErrorMessages.ReviewsArchived(1, 5), corrected.Value!.ReviewLimitNotice);
            return true;
        });
        commands.AssertRun(enabled: true);
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Unit of work")]
    [Trait("TestCase", "BR-003-T26")]
    public async Task SettingsEditInvalidatesTheReadAndRollbackDiscardsTheReplacement()
    {
        var movie = await CreateMovieAsync(reviewCount: 3);
        var commands = new RefreshCommands();
        await using var request = CreateMeasuredContext(commands);
        var work = TestPersistence.Work(request);
        await Assert.ThrowsAsync<OperationCanceledException>(() => work.ExecuteInTransactionAsync<bool>(async () =>
        {
            Assert.Equal(10, (await work.GetBusinessRuleSettingsAsync()).MaxReviewsPerMovie);
            commands.AssertRun(enabled: false);
            var edit = request.Attach(new BusinessRuleSettings { Id = 1 });
            edit.Property(s => s.MaxReviewsPerMovie).CurrentValue = 2;
            await work.SaveChangesAsync();
            Assert.Equal(2, (await work.GetBusinessRuleSettingsAsync()).MaxReviewsPerMovie);
            Assert.Equal(2, await request.CountReviewsAsync(movie.Id));
            commands.AssertRun(enabled: true);
            throw new OperationCanceledException();
        }));

        Assert.Equal(3, await Db.CountReviewsAsync(movie.Id));
        var restored = await work.ExecuteInTransactionAsync(work.GetBusinessRuleSettingsAsync);
        Assert.Equal(10, restored.MaxReviewsPerMovie);
        commands.AssertRun(enabled: false);

        // Standalone reads are never cached on the scoped unit of work.
        Assert.Equal(10, (await work.GetBusinessRuleSettingsAsync()).MaxReviewsPerMovie);
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 9");
        Assert.Equal(9, (await work.GetBusinessRuleSettingsAsync()).MaxReviewsPerMovie);
    }

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Concurrency")]
    [Trait("TestCase", "BR-003-T27")]
    public async Task DeadlockRetryReadsTheLimitCommittedByTheOtherTransaction()
    {
        await CreateMovieAsync();
        await using var other = await Db.Database.BeginTransactionAsync();
        await Db.Database.ExecuteSqlRawAsync("SELECT Id FROM dbo.MovieMetadata WITH (TABLOCKX, HOLDLOCK)");
        var commands = new RefreshCommands();
        await using var request = CreateMeasuredContext(commands);
        var work = TestPersistence.Work(request);
        Task? update = null;
        var attempts = 0;

        var limit = await work.ExecuteInTransactionAsync(async () =>
        {
            attempts++;
            if (update is not null) await update;
            var settings = await work.GetBusinessRuleSettingsAsync();
            commands.AssertRun(enabled: false);
            if (attempts == 1)
            {
                Assert.Equal(10, settings.MaxReviewsPerMovie);
                // This transaction holds settings and needs movies. The other holds movies and needs settings.
                await request.Database.ExecuteSqlRawAsync("SET DEADLOCK_PRIORITY LOW");
                update = ChangeLimitAsync();
                await request.Database.ExecuteSqlRawAsync("SELECT Id FROM dbo.MovieMetadata WITH (HOLDLOCK)");
            }
            return settings.MaxReviewsPerMovie;
        });

        Assert.Equal(2, attempts);
        Assert.Equal(8, limit);

        async Task ChangeLimitAsync()
        {
            await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 8");
            await other.CommitAsync();
        }
    }

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Unit of work")]
    [Trait("TestCase", "BR-003-T24")]
    public async Task SettingsAreReadOnceWhenNeededAndNeverReusedAcrossStandaloneSaves()
    {
        var commands = new RefreshCommands();
        await using var request = CreateMeasuredContext(commands);
        var work = TestPersistence.Work(request);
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
        var work = TestPersistence.Work(Db);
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
        var work = TestPersistence.Work(Db);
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
        await using var services = new ServiceCollection()
            .AddScoped(_ => CreateMeasuredContext(commands))
            .AddMovieUnitOfWork()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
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

    [Fact]
    public async Task WorkerFailureLogsTheOperationAndRetryInterval()
    {
        var clock = new TestClock();
        var capture = new LogCapture("Production");
        using var factory = LoggerFactory.Create(capture.Configure);
        await using var services = new ServiceCollection()
            .AddScoped<IUnitOfwork>(_ => throw new InvalidOperationException("Refresh unavailable"))
            .BuildServiceProvider();
        using var worker = new ReviewRefreshService(services.GetRequiredService<IServiceScopeFactory>(),
            clock, factory.CreateLogger<ReviewRefreshService>());
        await worker.StartAsync(CancellationToken.None);
        await clock.ExpectDelayAsync(BusinessRuleSettings.DefaultReviewRefreshIntervalMinutes);
        await worker.StopAsync(CancellationToken.None);

        var failure = Assert.Single(capture.Entries);
        failure.AssertStandardFields("Worker");
        Assert.Equal(LogLevel.Error, failure.Level);
        Assert.Equal(nameof(ReviewRefreshService), failure.Fields["SourceClass"]);
        Assert.Equal("Failed", failure.Fields["Outcome"]);
        Assert.Equal(nameof(InvalidOperationException), failure.Fields["ExceptionType"]);
        Assert.Equal((double)BusinessRuleSettings.DefaultReviewRefreshIntervalMinutes, failure.Fields["RetryAfterMinutes"]);
    }

    // Intercept only the context under test. Check one settings read and any refresh it drives.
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
