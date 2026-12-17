using System.Data.Common;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Services;
using MovieAPI.Tests.Endpoints;
using MovieAPI.Tests.Fixtures;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Services;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class ServiceWriteIntegrationTests : DatabaseFixture
{
    [Theory]
    [InlineData("Development", false)]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task TransactionDebugLogsDistinguishCommitFromRejection(string environment, bool flushOnly)
    {
        var capture = new LogCapture(environment);
        await using var services = new ServiceCollection()
            .AddLogging(builder =>
            {
                capture.Configure(builder);
                if (flushOnly)
                    builder.AddFilter("MovieAPI.Data.Transactions", LogLevel.Warning)
                        .AddFilter("MovieAPI.Data.Transactions.Flush", LogLevel.Debug);
            })
            .AddScoped<MovieContext>(_ => CreateContext())
            .AddMovieUnitOfWork()
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var genres = ServiceManager.Create(scope.ServiceProvider.GetRequiredService<IUnitOfwork>()).Genres;

        Assert.True((await genres.CreateGenreAsync(new() { Name = "Example" })).IsSuccess);
        Assert.False((await genres.CreateGenreAsync(new() { Name = " " })).IsSuccess);

        if (environment == "Production")
        {
            Assert.Empty(capture.Entries);
            return;
        }

        Assert.All(capture.Entries, entry =>
        {
            entry.AssertStandardFields("Transaction");
            Assert.Equal(LogLevel.Debug, entry.Level);
            Assert.DoesNotContain("Example", entry.Message);
        });
        if (flushOnly)
        {
            var entry = Assert.Single(capture.Entries);
            Assert.IsType<Guid>(entry.Fields["TransactionId"]);
            Assert.Equal("Flush", entry.Operation);
            Assert.IsType<double>(entry.Fields["ElapsedMs"]);
            Assert.Equal("UnitOfWork", entry.Fields["SourceClass"]);
            Assert.Equal(1, entry.Fields["EntryCount"]);
            Assert.Equal("Example", await Db.Genre.Select(g => g.Name).SingleAsync());
            return;
        }

        var attempts = capture.Entries.GroupBy(entry => entry.Fields["TransactionId"]).ToArray();
        Assert.Equal(2, attempts.Length);
        AssertTimings(attempts[0], "Committed", "Begin", "Validation", "Flush", "PostSave", "Commit");
        AssertTimings(attempts[1], "RolledBack", "Begin", "Rollback");

        static void AssertTimings(IEnumerable<LogCapture.Entry> entries, string outcome, params string[] phases)
        {
            var timed = entries.Where(entry => entry.Fields["ElapsedMs"] is not null).ToArray();
            Assert.Equal(phases.Append("Attempt"), timed.Select(entry => entry.Operation));
            Assert.Equal(outcome, timed[^1].Fields["Outcome"]);
            var total = Assert.IsType<double>(timed[^1].Fields["ElapsedMs"]);
            foreach (var step in timed)
                Assert.InRange(Assert.IsType<double>(step.Fields["ElapsedMs"]), 0, total);
        }
    }

    [Fact]
    public async Task ControllerAndDatabaseLogsShareTheRequestTraceId()
    {
        var capture = new LogCapture("Development");
        using var factory = LoggerFactory.Create(capture.Configure);
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request, factory), capture);
        using var client = app.GetTestClient();
        using var response = await client.PostAsJsonAsync("/api/v2/genres", new { Name = "PrivateGenre" });
        response.EnsureSuccessStatusCode();

        var events = capture.Entries.Where(e => e.Fields.GetValueOrDefault("Category") is "Controller" or "Transaction").ToList();
        Assert.Single(events, e => e.Operation == "CreateGenre");
        Assert.Single(events, e => e.Operation == "Commit");
        var trace = Assert.Single(events.Select(e => e.Fields["TraceId"]).Distinct());
        Assert.NotEmpty(Assert.IsType<string>(trace));
        Assert.DoesNotContain(events, e => e.Message.Contains("PrivateGenre"));
    }

    [Fact]
    public async Task RejectionBeforeSavingPreservesEarlierWrites()
    {
        await using var request = CreateContext();
        await using var outer = await request.Database.BeginTransactionAsync();
        var genres = ServiceManager.Create(TestPersistence.Work(request)).Genres;
        var earlier = await genres.CreateGenreAsync(new() { Name = "Earlier" });
        Assert.True(earlier.IsSuccess);
        var missing = await genres.DeleteGenreAsync(int.MaxValue);
        Assert.Equal(ServiceError.NotFound, missing.Error);
        await outer.CommitAsync();
        Assert.Equal("Earlier", await Db.Genre.Select(g => g.Name).SingleAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectedChangesCannotLeakIntoTheNextServiceWrite(bool nested)
    {
        await using var request = CreateContext();
        await using var outer = nested ? await request.Database.BeginTransactionAsync() : null;
        var work = TestPersistence.Work(request);
        var rejected = await work.ExecuteWriteAsync<bool>(scope =>
        {
            scope.Genres.StageInsert("Rejected");
            return Task.FromResult(ServiceResult<bool>.Failure(ServiceError.Validation, "Invalid"));
        });

        Assert.False(rejected.IsSuccess);
        Assert.False(work.HasPendingChanges());
        var saved = await ServiceManager.Create(work).Genres.CreateGenreAsync(new() { Name = "Accepted" });
        Assert.True(saved.Value!.Id > 0);
        if (outer is not null) await outer.CommitAsync();
        Assert.Equal("Accepted", await Db.Genre.Select(g => g.Name).SingleAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TaggedWritesNeitherSaveNorDiscardTheCallersPendingEdits(bool nested)
    {
        await using var request = CreateContext();
        await using var outer = nested ? await request.Database.BeginTransactionAsync() : null;
        var work = TestPersistence.Work(request);
        var earlier = work.Genres.StageInsert("Caller");
        var genres = ServiceManager.Create(work).Genres;
        var rejected = await genres.CreateGenreAsync(new() { Name = "  " });
        Assert.Equal(ServiceError.Validation, rejected.Error);
        var created = await genres.CreateGenreAsync(new() { Name = "Service" });

        Assert.True(created.Value!.Id > 0);
        Assert.True(work.HasPendingChanges());
        Assert.Equal(0, earlier().Id);
        Assert.Equal("Service", await request.Genre.AsNoTracking().Select(g => g.Name).SingleAsync());
        await work.SaveChangesAsync();
        Assert.True(earlier().Id > 0);
        if (outer is not null) await outer.CommitAsync();
        Assert.Equal(["Caller", "Service"], await Db.Genre.OrderBy(g => g.Name).Select(g => g.Name).ToArrayAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectionAfterSavingEndsTheSharedTransaction(bool pendingEdits)
    {
        await using var request = CreateContext();
        await using var outer = await request.Database.BeginTransactionAsync();
        var work = TestPersistence.Work(request);
        work.Genres.StageInsert("Earlier");
        await work.SaveChangesAsync();
        if (pendingEdits) work.Genres.StageInsert("Pending");

        var result = await work.ExecuteWriteAsync<bool>(async scope =>
        {
            scope.Genres.StageInsert("Rejected");
            await scope.SaveChangesAsync();
            return ServiceResult<bool>.Failure(ServiceError.Validation, "Invalid");
        });

        Assert.False(result.IsSuccess);
        Assert.Null(request.Database.CurrentTransaction);
        Assert.False(await Db.Genre.AnyAsync());
        Assert.Equal(pendingEdits, work.HasPendingChanges());
        if (pendingEdits)
        {
            await work.SaveChangesAsync();
            Assert.Equal("Pending", await Db.Genre.Select(g => g.Name).SingleAsync());
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FailureDuringActorVerificationRollsBackBothInserts(bool nested, bool mars)
    {
        var connection = new SqlConnectionStringBuilder(Db.Database.GetConnectionString())
        {
            MultipleActiveResultSets = mars
        };
        var verify = new RejectVerification();
        await using var request = new MovieContext(new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(connection.ConnectionString).AddInterceptors(verify).Options);
        var work = TestPersistence.Work(request);
        await using var outer = nested ? await request.Database.BeginTransactionAsync() : null;
        work.Genres.StageInsert("Earlier");
        await work.SaveChangesAsync();
        request.SavedChanges += (_, _) => verify.AfterSave = true;
        var actors = ServiceManager.Create(work).Actors;
        var result = await actors.CreateActorAsync(new ActorCreateDTO { Name = "Alex", LastName = "Rivera" });

        Assert.True(verify.AfterSave);
        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal("Verification failed", result.Message);
        Assert.Empty(request.ChangeTracker.Entries());
        Assert.Null(request.Database.CurrentTransaction);
        Assert.Equal(!nested, await Db.Genre.AnyAsync(g => g.Name == "Earlier"));
        Assert.False(await Db.Actor.AnyAsync());
        Assert.False(await Db.Set<Person>().AnyAsync());
    }

    [Fact]
    public async Task LaterWriteCannotCommitAfterNestedRollbackInTheSameOperation()
    {
        var verify = new RejectVerification();
        await using var request = new MovieContext(new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(Db.Database.GetConnectionString()).AddInterceptors(verify).Options);
        var work = TestPersistence.Work(request);
        var services = ServiceManager.Create(work);
        var attemptedLaterWrite = false;
        var saves = 0;
        request.SavedChanges += (_, _) => saves++;

        await Assert.ThrowsAsync<InvalidOperationException>(() => work.ExecuteInTransactionAsync(async () =>
        {
            var first = await services.Genres.CreateGenreAsync(new() { Name = "Before rollback" });
            Assert.True(first.IsSuccess);

            request.SavedChanges += (_, _) => verify.AfterSave = true;
            var actor = await services.Actors.CreateActorAsync(new() { Name = "Alex", LastName = "Rivera" });
            Assert.Equal(ServiceError.Conflict, actor.Error);
            Assert.Equal("Verification failed", actor.Message);

            // The outer operation is still running. This write must not commit independently.
            attemptedLaterWrite = true;
            return await services.Genres.CreateGenreAsync(new() { Name = "After rollback" });
        }));

        Assert.True(attemptedLaterWrite);
        Assert.Equal(2, saves);
        Assert.Null(request.Database.CurrentTransaction);
        Assert.False(await Db.Actor.AnyAsync());
        Assert.False(await Db.Set<Person>().AnyAsync());
        Assert.Empty(await Db.Genre.Select(g => g.Name).ToListAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReturningAFailedServiceResultRollsBackEarlierSaves(bool afterSave)
    {
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var genres = ServiceManager.Create(work).Genres;

        var result = await work.ExecuteInTransactionAsync(async () =>
        {
            var first = await genres.CreateGenreAsync(new() { Name = "Earlier" });
            Assert.True(first.IsSuccess);
            if (!afterSave) return await genres.DeleteGenreAsync(int.MaxValue);

            return await work.ExecuteWriteAsync<bool>(async scope =>
            {
                scope.Genres.StageInsert("Rejected");
                await scope.SaveChangesAsync();
                return ServiceResult<bool>.Failure(ServiceError.Validation, "Invalid");
            });
        });

        Assert.Equal(afterSave ? ServiceError.Validation : ServiceError.NotFound, result.Error);
        Assert.Null(request.Database.CurrentTransaction);
        Assert.Empty(await Db.Genre.Select(g => g.Name).ToListAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IgnoringANestedRejectionAfterSavingCannotCommit(bool separateTracker)
    {
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var reachedEnd = false;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => work.ExecuteInTransactionAsync(async () =>
        {
            if (separateTracker) work.Genres.StageInsert("Pending");
            var rejected = await work.ExecuteWriteAsync<bool>(async scope =>
            {
                scope.Genres.StageInsert("Rejected");
                await scope.SaveChangesAsync();
                return ServiceResult<bool>.Failure(ServiceError.Validation, "Invalid");
            });
            Assert.False(rejected.IsSuccess);
            reachedEnd = true;
            return true;
        }));

        Assert.True(reachedEnd);
        Assert.Contains("rollback", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(request.Database.CurrentTransaction);
        Assert.Empty(await Db.Genre.Select(g => g.Name).ToListAsync());
        var next = await ServiceManager.Create(work).Genres.CreateGenreAsync(new() { Name = "Independent" });
        Assert.True(next.IsSuccess);
        Assert.Equal("Independent", await Db.Genre.Select(g => g.Name).SingleAsync());
    }

    [Fact]
    public async Task CaughtSaveFailureCannotStartAnotherTransactionInsideTheCallback()
    {
        await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var capture = new LogCapture("Development");
        using var factory = LoggerFactory.Create(capture.Configure);
        var work = TestPersistence.Work(request, factory);
        var caught = false;

        await Assert.ThrowsAsync<InvalidOperationException>(() => work.ExecuteInTransactionAsync(async () =>
        {
            (await request.Set<Budget>().SingleAsync()).Amount = 1_000_001m;
            await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);
            caught = true;
            work.Genres.StageInsert("Escaped");
            return await work.SaveChangesAsync();
        }));

        Assert.True(caught);
        Assert.Contains(capture.Entries, entry => entry.Operation == "Flush");
        Assert.DoesNotContain(capture.Entries, entry => entry.Operation is "PostSave" or "Commit");
        Assert.Equal("Failed", Assert.Single(capture.Entries, entry => entry.Operation == "Attempt").Fields["Outcome"]);
        Assert.False(await Db.Genre.AnyAsync(g => g.Name == "Escaped"));
    }

    [Fact]
    public async Task DeadlockAfterSavingReplaysTheWholeTaggedOperationWithFreshGeneratedIds()
    {
        await CreateMovieAsync();
        await using var other = await Db.Database.BeginTransactionAsync();
        await Db.Database.ExecuteSqlRawAsync("SELECT Id FROM dbo.MovieMetadata WITH (TABLOCKX, HOLDLOCK)");
        await using var request = CreateContext();
        await request.Database.OpenConnectionAsync();
        await request.Database.ExecuteSqlRawAsync("SET DEADLOCK_PRIORITY LOW");
        var attempts = new List<int>();
        Task? competingWrite = null;
        request.SavedChanges += (_, _) =>
        {
            attempts.Add(request.ChangeTracker.Entries<Genre>().Single().Property(g => g.Id).CurrentValue);
            if (attempts.Count != 1) return;
            // We own the new genre row. The other transaction owns the movie table.
            competingWrite = LockGenresAsync();
            request.Database.ExecuteSqlRaw("SELECT Id FROM dbo.MovieMetadata WITH (HOLDLOCK)");
        };

        var capture = new LogCapture("Development");
        using var factory = LoggerFactory.Create(capture.Configure);
        var genres = ServiceManager.Create(TestPersistence.Work(request, factory)).Genres;
        var result = await genres.CreateGenreAsync(new() { Name = "Retry" });
        await competingWrite!;
        Assert.Equal(2, attempts.Count);
        var totals = capture.Entries.Where(entry => entry.Operation == "Attempt").ToArray();
        Assert.Equal(2, totals.Length);
        Assert.Equal("Retrying", totals[0].Fields["Outcome"]);
        Assert.Equal("Committed", totals[1].Fields["Outcome"]);
        Assert.Equal(totals[0].Fields["TraceId"], totals[1].Fields["TraceId"]);
        Assert.NotEqual(totals[0].Fields["TransactionId"], totals[1].Fields["TransactionId"]);
        var commit = Assert.Single(capture.Entries, entry => entry.Operation == "Commit");
        Assert.Equal(totals[1].Fields["TransactionId"], commit.Fields["TransactionId"]);
        Assert.NotEqual(attempts[0], attempts[1]);
        Assert.Equal(attempts[1], result.Value!.Id);
        Assert.Equal(result.Value.Id, await Db.Genre.Where(g => g.Name == "Retry").Select(g => g.Id).SingleAsync());

        async Task LockGenresAsync()
        {
            await Db.Database.ExecuteSqlRawAsync("SELECT Id FROM dbo.Genre WITH (TABLOCKX, HOLDLOCK)");
            await other.CommitAsync();
        }
    }

    // Reject the untracked verification read after EF has successfully written the actor and person.
    private sealed class RejectVerification : DbCommandInterceptor
    {
        public bool AfterSave { get; set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (AfterSave && command.CommandText.Contains("FROM [Actor]"))
                throw new BusinessRuleConflictException("Verification failed");
            return ValueTask.FromResult(result);
        }
    }
}
