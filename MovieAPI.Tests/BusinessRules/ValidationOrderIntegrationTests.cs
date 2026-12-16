using System.Data.Common;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Services;
using MovieAPI.Tests.Endpoints;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class ValidationOrderIntegrationTests : DatabaseFixture
{
    [Fact]
    public async Task InvalidFieldsReturnTogetherWithoutReadingReferencesOrSaving()
    {
        var log = new Commands();
        await using var request = Observe(log);
        request.Add(new MovieMetadata { Title = " ", Year = -1, Duration = 0, GenreId = int.MaxValue });

        var failure = await Assert.ThrowsAsync<BusinessRuleValidationException>(TestPersistence.Work(request).SaveChangesAsync);

        Assert.Equal(["Duration", "Title", "Year"], failure.Errors!.Keys.Order());
        Assert.Empty(log.Sql);
        Assert.Empty(request.ChangeTracker.Entries());
    }

    [Fact]
    public async Task MissingReferencesReturnTogetherBeforeDuplicateTitleOrPolicyLookups()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        var log = new Commands();
        await using var request = Observe(log);
        request.Add(new MovieMetadata
        {
            Title = movie.Title, Year = 2020, Duration = 120, GenreId = int.MaxValue,
            Details = new MovieDetails
            {
                Synopsis = "A story", Language = null!, LanguageId = int.MaxValue,
                Budget = new Budget { CurrencyId = int.MaxValue, Amount = 10 }
            }
        });
        // PersonId exists only in EF metadata. Both actors refer to the same missing person.
        request.Add(new Actor { Person = null! }).Property<int>("PersonId").CurrentValue = int.MaxValue;
        request.Add(new Actor { Person = null! }).Property<int>("PersonId").CurrentValue = int.MaxValue;

        var failure = await Assert.ThrowsAsync<BusinessRuleValidationException>(TestPersistence.Work(request).SaveChangesAsync);

        Assert.Equal(["CurrencyId", "GenreId", "LanguageId", "PersonId"], failure.Errors!.Keys.Order());
        Assert.Equal(ErrorMessages.PersonNotFound, Assert.Single(failure.Errors["PersonId"]));
        Assert.Equal(4, log.Sql.Count);
        Assert.Single(log.Sql, sql => sql.Contains("FROM [Person]"));
        Assert.DoesNotContain(log.Sql, sql => sql.Contains("MovieMetadata") || sql.Contains("BusinessRuleSettings"));
        Assert.Empty(request.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ConflictsShareOneOwnershipReadAndStopBeforeSettingsAndWrites()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        var log = new Commands();
        await using var request = Observe(log);
        request.Add(new MovieMetadata { Title = movie.Title, Year = 2024, Duration = 120, GenreId = movie.GenreId });
        request.Add(new MovieDetails
        {
            MovieId = movie.Id, Synopsis = "Another story", LanguageId = movie.Details!.LanguageId,
            Language = null!, BudgetId = movie.Details.BudgetId, Budget = null!
        });
        request.Set<Dictionary<string, object>>("MovieActor").Add(new()
        {
            ["MovieId"] = movie.Id, ["ActorId"] = movie.Actors.Single().Id
        });
        request.Add(new Budget { CurrencyId = movie.Details.Budget.CurrencyId, Amount = 10 });

        var failure = await Assert.ThrowsAsync<BusinessRuleConflictException>(TestPersistence.Work(request).SaveChangesAsync);

        Assert.Equal(["ActorId", "BudgetId", "MovieId", "Title"], failure.Errors!.Keys.Order());
        Assert.Single(log.Sql, sql => sql.Contains("FROM [MovieDetails]"));
        Assert.DoesNotContain(log.Sql, sql => sql.Contains("BusinessRuleSettings") || sql.Contains("INSERT"));
        Assert.Empty(request.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData(9, false, false)]
    [InlineData(1_000_001, true, false)]
    [InlineData(10, true, true)]
    public async Task MinimumPrecedesLocksAndSavedLimitsPrecedeReviewRefresh(int amount, bool writes, bool refreshes)
    {
        var movie = await CreateMovieAsync(reviewCount: 2, movieKey: "m03");
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = 10");
        var log = new Commands();
        await using var request = Observe(log);
        var work = TestPersistence.Work(request);
        (await request.Set<Budget>().SingleAsync()).Amount = amount;
        (await request.MovieMetadata.SingleAsync()).Year--;
        log.Sql.Clear();
        request.SavedChanges += (_, _) => log.Sql.Add("Saved");

        if (refreshes) await work.SaveChangesAsync();
        else
        {
            var failure = await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);
            Assert.Equal("BudgetAmount", failure.Field);
            Assert.Equal(movie.Year, await Db.MovieMetadata.Select(m => m.Year).SingleAsync());
            Assert.Equal(movie.Details!.Budget.Amount, await Db.Set<Budget>().Select(b => b.Amount).SingleAsync());
        }

        var stages = new List<string> { "BusinessRuleSettings" };
        if (writes) stages.AddRange(["UPDLOCK", "Saved", "Movie limit snapshots"]);
        if (refreshes) stages.Add("RefreshActiveReviews");
        string[] markers = ["BusinessRuleSettings", "UPDLOCK", "Saved", "Movie limit snapshots", "RefreshActiveReviews"];
        var actual = log.Sql.SelectMany(sql => markers.Where(marker => sql.Contains(marker)));
        Assert.Equal(stages, actual);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PatchReturnsOnlyErrorsFromTheFirstFailingStageWithoutLoadingCastOrReviews(bool invalidFields)
    {
        var movie = await CreateMovieAsync(reviewCount: 2, movieKey: "m03");
        var log = new Commands();
        await using var request = Observe(log);
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        var patch = invalidFields ? """
            [{"op":"replace","path":"/title","value":" "},
             {"op":"replace","path":"/year","value":-1},
             {"op":"replace","path":"/duration","value":0},
             {"op":"replace","path":"/genreId","value":2147483647}]
            """ : """
            [{"op":"replace","path":"/genreId","value":2147483647},
             {"op":"replace","path":"/languageId","value":2147483647},
             {"op":"replace","path":"/currencyId","value":2147483647}]
            """;
        using var body = new StringContent(patch, Encoding.UTF8, "application/json-patch+json");
        using var response = await client.PatchAsync($"/api/v2/movies/{movie.Id}", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = json.RootElement.GetProperty("errors").EnumerateObject().Select(e => e.Name);
        string[] expected = invalidFields ? ["Duration", "Title", "Year"] : ["CurrencyId", "GenreId", "LanguageId"];
        Assert.Equal(expected, errors.Order());
        Assert.Equal(invalidFields ? 1 : 4, log.Sql.Count);
        Assert.DoesNotContain(log.Sql, sql => sql.Contains("MovieActor") || sql.Contains("Review"));
        Assert.Empty(request.ChangeTracker.Entries());
    }

    [Fact]
    public async Task TitleAndSynopsisEditsSkipLimitsAndReviews()
    {
        await CreateMovieAsync(reviewCount: 2, movieKey: "m03");
        var log = new Commands();
        await using var request = Observe(log);
        var work = TestPersistence.Work(request);
        var movie = await request.MovieMetadata.Include(m => m.Details).SingleAsync();
        log.Sql.Clear();
        movie.Title = "A new title";
        await work.SaveChangesAsync();

        Assert.Single(log.Sql, sql => sql.Contains("FROM [MovieMetadata]") && sql.Contains("[Title]"));
        Assert.DoesNotContain(log.Sql, sql => sql.Contains("BusinessRuleSettings") || sql.Contains("Movie limit snapshots") ||
            sql.Contains("MovieActor") || sql.Contains("Budget") || sql.Contains("Review"));

        log.Sql.Clear();
        movie.Details!.Synopsis = "A new synopsis";
        await work.SaveChangesAsync();
        Assert.Single(log.Sql);
        Assert.Contains("UPDATE [MovieDetails]", log.Sql[0]);
    }

    [Fact]
    public async Task BudgetOnlyChecksNeverCountActors()
    {
        await CreateMovieAsync(movieKey: "m03");
        var log = new Commands();
        await using var request = Observe(log);
        (await request.Set<Budget>().SingleAsync()).Amount = 1_000_001m;
        var failure = await Assert.ThrowsAsync<BusinessRuleValidationException>(TestPersistence.Work(request).SaveChangesAsync);
        Assert.Equal("BudgetAmount", failure.Field);
        var sql = Assert.Single(log.Sql, command => command.Contains("Movie limit snapshots"));
        Assert.Contains("[Budget]", sql);
        Assert.DoesNotContain("MovieActor", sql);
        Assert.DoesNotContain("[Actor]", sql);
    }

    [Fact]
    public async Task OneSaveKeepsTheCastAndBudgetChecksScopedToTheirOwnMovies()
    {
        var first = await CreateMovieAsync(movieKey: "m02");
        var second = await CreateMovieAsync(movieKey: "m03");
        var actor = await CreateMovieAsync(movieKey: "m01");
        var log = new Commands();
        await using var request = Observe(log);
        await using var transaction = await request.Database.BeginTransactionAsync();
        // Simulate unrelated historical violations outside the unit of work.
        await request.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxActorsPerDocumentary = 2");
        await request.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT dbo.MovieActor (MovieId, ActorId) VALUES ({first.Id}, {actor.Actors.First().Id})");
        await request.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.Budget SET Amount = 1000001 WHERE Id = {second.Details!.BudgetId}");

        var work = TestPersistence.Work(request);
        (await request.Set<Budget>().SingleAsync(b => b.Id == first.Details!.BudgetId)).Amount = 100;
        await work.Actors.StageActorAssignmentToMovieAsync(actor.Actors.Last().Id, second.Id);
        await work.SaveChangesAsync();
        Assert.Single(log.Sql, sql => sql.Contains("Movie limit snapshots"));
        Assert.Equal(2, await request.MovieMetadata.Where(m => m.Id == second.Id).Select(m => m.Actors.Count).SingleAsync());
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task AssigningAnActorTracksOnlyTheNewCreditAndSkipsReviewAndProfileReads()
    {
        var movie = await CreateMovieAsync(reviewCount: 2, movieKey: "m03");
        var other = await CreateMovieAsync(movieKey: "m01");
        var actorId = other.Actors.First().Id;
        var log = new Commands();
        await using var request = Observe(log);
        var actors = ServiceManager.Create(TestPersistence.Work(request)).Actors;

        var result = await actors.AddActorToMovieAsync(movie.Id, actorId);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal("MovieActor", Assert.Single(request.ChangeTracker.Entries()).Metadata.Name);
        var limits = Assert.Single(log.Sql, sql => sql.Contains("Movie limit snapshots"));
        Assert.Contains("MovieActor", limits);
        Assert.DoesNotContain("Budget", limits);
        Assert.DoesNotContain("MovieDetails", limits);
        Assert.DoesNotContain(log.Sql, sql => sql.Contains("FROM [Review]") || sql.Contains("ActorView") || sql.Contains("Person"));
        Assert.True(await Db.MovieMetadata.AnyAsync(m => m.Id == movie.Id && m.Actors.Any(a => a.Id == actorId)));
    }

    private MovieContext Observe(Commands log) => new(new DbContextOptionsBuilder<MovieContext>()
        .UseSqlServer(Db.Database.GetConnectionString()).AddInterceptors(log).Options);

    private sealed class Commands : DbCommandInterceptor
    {
        public List<string> Sql { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Sql.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
