using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Presentation.Responses;
using MovieAPI.Core.Models;
using MovieAPI.Data.Repositories;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
[Trait("TestType", "HTTP")]
public class MovieDetailsHttpTests : DatabaseFixture
{
    [Fact]
    public async Task MovieFiltersDistinguishStageNamesFromPersonalNamesAndMatchOneCredit()
    {
        var lucia = new Person { Name = "Lucia", LastName = "Kull" };
        var rossio = new Person { Name = "Great", LastName = "Rossio" };
        var first = await CreateMovieAsync();
        var second = await CreateMovieAsync();
        var third = await CreateMovieAsync();
        var alias = new Actor { Person = lucia, StageName = "Great Rossio" };
        first.Actors.Add(alias);
        second.Actors.Add(new Actor { Person = lucia, StageName = "Luna" });
        third.Actors.Add(new Actor { Person = rossio });
        await Db.SaveChangesAsync();

        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();

        await CheckAsync("actor=Great%20Rossio", third.Id);
        await CheckAsync("stageName=Great%20Rossio", first.Id);
        await CheckAsync("actor=Lucia%20Kull", first.Id, second.Id);
        await CheckAsync($"actorId={alias.Id}", first.Id);
        await CheckAsync("actor=Lucia%20Kull&stageName=Great%20Rossio", first.Id);
        await CheckAsync($"personId={lucia.Id}", first.Id, second.Id);
        await CheckAsync($"personId={lucia.Id}&stageName=Luna", second.Id);

        // Even when both people appear in one cast, a single credit must satisfy all filters.
        third.Actors.Add(alias);
        await Db.SaveChangesAsync();
        await CheckAsync("actor=Great%20Rossio&stageName=Great%20Rossio");
        await CheckAsync($"actorId={alias.Id}&stageName=Luna");
        await CheckAsync("stageName=Great%20Rossio", first.Id, third.Id);
        await CheckAsync($"personId={rossio.Id}&actorId={alias.Id}");

        // A shared personal name must not broaden an ID search. Two credits still give one movie.
        var otherLucia = new Person { Name = "Lucia", LastName = "Kull" };
        var fourth = await CreateMovieAsync();
        fourth.Actors.Add(new Actor { Person = otherLucia });
        second.Actors.Add(alias);
        await Db.SaveChangesAsync();
        await CheckAsync($"personId={lucia.Id}", first.Id, second.Id, third.Id);
        await CheckAsync($"personId={otherLucia.Id}", fourth.Id);
        await CheckAsync($"personId={int.MaxValue}");

        async Task CheckAsync(string filter, params int[] expected)
        {
            var page = await client.GetFromJsonAsync<JsonElement>(
                $"/api/v2/movies?{filter}&withReviews=false&withDetails=false");
            Assert.Equal(expected.Length, page.GetProperty("totalItems").GetInt32());
            Assert.Equal(expected, page.GetProperty("items").EnumerateArray().Select(m => m.GetProperty("id").GetInt32()));
        }
    }

    [Fact]
    public async Task PersonFilterRequiresTheSamePersonInEachRequestedRole()
    {
        var people = await CreateReviewersAsync(2);
        var author = people[0];
        var other = people[1];
        var first = await CreateMovieAsync();
        var second = await CreateMovieAsync();
        var castOnly = await CreateMovieAsync();
        var unrelated = await CreateMovieAsync();
        unrelated.Reviews.Add(new Review { Reviewer = other, Rating = Rating.Good });
        var actor = new Actor { Person = author };
        first.Actors.Add(actor);
        first.Actors.Add(new Actor { Person = other });
        castOnly.Actors.Add(actor);
        castOnly.Reviews.Add(new Review { Reviewer = other, Rating = Rating.Excellent });
        first.Reviews.Add(new Review { Reviewer = author, Rating = Rating.Good });
        first.Reviews.Add(new Review { Reviewer = author, Rating = Rating.Excellent });
        first.Reviews.Add(new Review { Reviewer = other, Rating = Rating.Fair });
        second.Reviews.Add(new Review { Reviewer = author, Rating = Rating.Good });
        await Db.SaveChangesAsync();

        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        var url = $"/api/v2/movies?personId={author.Id}";
        var page = await client.GetFromJsonAsync<JsonElement>(url + "&withActors=false&pageSize=1&page=2");
        Assert.Equal(2, page.GetProperty("totalItems").GetInt32());
        var item = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(second.Id, item.GetProperty("id").GetInt32());
        Assert.False(item.TryGetProperty("actors", out _));
        Assert.Single(item.GetProperty("reviews").EnumerateArray());

        var cast = await client.GetFromJsonAsync<JsonElement>(url + "&withReviews=false");
        Assert.Equal(new[] { first.Id, castOnly.Id }, cast.GetProperty("items").EnumerateArray()
            .Select(m => m.GetProperty("id").GetInt32()));

        var both = await client.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(1, both.GetProperty("totalItems").GetInt32());
        var match = Assert.Single(both.GetProperty("items").EnumerateArray());
        Assert.Equal(first.Id, match.GetProperty("id").GetInt32());
        Assert.Equal(actor.Id, Assert.Single(match.GetProperty("actors").EnumerateArray()).GetProperty("id").GetInt32());
        var reviews = match.GetProperty("reviews").EnumerateArray().ToArray();
        Assert.Equal(2, reviews.Length);
        Assert.All(reviews, r => Assert.Equal($"{author.Name} {author.LastName}", r.GetProperty("reviewerName").GetString()));

        var either = await client.GetFromJsonAsync<JsonElement>(url + "&withActors=false&withReviews=false");
        Assert.Equal(3, either.GetProperty("totalItems").GetInt32());
        var items = either.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(new[] { first.Id, second.Id, castOnly.Id }, items.Select(m => m.GetProperty("id").GetInt32()));
        Assert.All(items, m =>
        {
            Assert.False(m.TryGetProperty("actors", out _));
            Assert.False(m.TryGetProperty("reviews", out _));
        });
    }

    [Fact]
    public async Task CountryPatchDistinguishesOmittedEmptyAndNullInStorageAndJson()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        var url = $"/api/v2/movies/{movie.Id}";
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();

        await CheckPatchAsync("""{"op":"replace","path":"/year","value":2025}""", "Sweden");
        await CheckPatchAsync("""{"op":"replace","path":"/country","value":""}""", "");
        await CheckPatchAsync("""{"op":"replace","path":"/movie/country","value":null}""", null);

        async Task CheckPatchAsync(string operation, string? expected)
        {
            using var body = new StringContent($"[{operation}]", Encoding.UTF8, "application/json-patch+json");
            using var response = await client.PatchAsync(url, body);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var stored = await Db.MovieMetadata.Select(m => m.Country).SingleAsync();
            Assert.Equal(expected, stored);
            var read = await client.GetFromJsonAsync<JsonElement>(url);
            Assert.Equal(expected, read.GetProperty("country").GetString());
        }
    }

    [Fact]
    [Trait("BusinessRule", "BR-004")]
    [Trait("TestCase", "BR-004-T04")]
    public async Task MetadataPutPreservesDetailsAndOnlyExplicitDeleteRemovesTheirBudget()
    {
        var movie = await CreateMovieAsync(movieKey: "m01", reviewCount: 1);
        var original = movie.Details!;
        var url = $"/api/v2/movies/{movie.Id}";
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();

        using var put = await client.PutAsJsonAsync(url, new MovieUpdateDTO
        {
            Title = "Retitled", Year = movie.Year, Duration = movie.Duration,
            Country = movie.Country, GenreId = movie.GenreId
        });
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        var saved = await client.GetFromJsonAsync<MovieDetailResponse>(url + "/details");
        Assert.Equal("Retitled", saved!.Movie.Title);
        Assert.Equal(original.Synopsis, saved.Details!.Synopsis);
        Assert.Equal(original.Budget.Amount, saved.Details.BudgetAmount);
        Assert.Equal(original.BudgetId, await Db.Set<MovieDetails>().Select(d => d.BudgetId).SingleAsync());
        Assert.Equal(original.Id, await Db.Set<MovieDetails>().Select(d => d.Id).SingleAsync());

        using var deleted = await client.DeleteAsync(url + "/details");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(await Db.Set<MovieDetails>().AnyAsync());
        Assert.False(await Db.Set<Budget>().AnyAsync());
        var remaining = await client.GetFromJsonAsync<MovieDetailResponse>(url + "/details");
        Assert.Equal(saved.Movie, remaining!.Movie);
        Assert.Null(remaining.Details);
        Assert.Equal(movie.Actors.Select(a => a.Id).Order(), remaining.Actors.Select(a => a.Id).Order());
        Assert.Equal(movie.Reviews.Single().Id, Assert.Single(remaining.Reviews).Id);
        using var again = await client.DeleteAsync(url + "/details");
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }

    [Fact]
    [Trait("BusinessRule", "BR-004")]
    [Trait("TestCase", "BR-004-T05")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T13")]
    public async Task DetailsPutCreatesThenReplacesOneBudgetAndValidatesChanges()
    {
        var source = await CreateMovieAsync(movieKey: "m03");
        var movie = new MovieMetadata { Title = "New documentary", GenreId = source.GenreId, Year = 2025, Duration = 600 };
        Db.Add(movie);
        await Db.SaveChangesAsync();
        var url = $"/api/v2/movies/{movie.Id}/details";
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        var input = new MovieDetailsUpdateDTO
        {
            Synopsis = "A story", LanguageId = source.Details!.LanguageId,
            CurrencyId = source.Details.Budget.CurrencyId, BudgetAmount = 100
        };
        using var missing = await client.PutAsJsonAsync("/api/v2/movies/2147483647/details", input);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var created = await client.PutAsJsonAsync(url, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.EndsWith(url, created.Headers.Location!.ToString());
        var rows = Db.Set<MovieDetails>().Where(d => d.MovieId == movie.Id).Select(d => new { d.Id, d.BudgetId });
        var keys = await rows.SingleAsync();

        input.BudgetAmount = 1_000_000;
        input.Synopsis = "Revised";
        using var replaced = await client.PutAsJsonAsync(url, input);
        Assert.Equal(HttpStatusCode.NoContent, replaced.StatusCode);
        Assert.Equal(keys, await rows.SingleAsync());
        Assert.Equal(2, await Db.Set<Budget>().CountAsync());

        input.Synopsis = "Must roll back";
        input.BudgetAmount = -1;
        using var negative = await client.PutAsJsonAsync(url, input);
        Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);
        input.BudgetAmount = 1_000_001;
        using var excessive = await client.PutAsJsonAsync(url, input);
        Assert.Equal(HttpStatusCode.BadRequest, excessive.StatusCode);
        var problem = await excessive.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty("BudgetAmount", out _));
        input.BudgetAmount = 5;
        input.LanguageId = int.MaxValue;
        using var unknown = await client.PutAsJsonAsync(url, input);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        using var incomplete = await client.PutAsJsonAsync(url, new { synopsis = "Incomplete" });
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);

        var result = await client.GetFromJsonAsync<MovieDetailResponse>(url);
        Assert.Equal(movie.Title, result!.Movie.Title);
        Assert.Equal("Revised", result.Details!.Synopsis);
        Assert.Equal(1_000_000m, result.Details.BudgetAmount);
        Assert.Equal(source.Details.LanguageId, result.Details.LanguageId);
    }

    [Theory]
    [Trait("BusinessRule", "BR-004")]
    [Trait("TestCase", "BR-004-T06")]
    [InlineData("/details")]
    [InlineData("")]
    public async Task PatchWithoutDetailsCanEditYearButCannotCreateDetails(string prefix)
    {
        var source = await CreateMovieAsync(movieKey: "m01");
        var movie = new MovieMetadata { Title = "No details", GenreId = source.GenreId, Year = 2020, Duration = 600 };
        Db.Add(movie);
        await Db.SaveChangesAsync();
        var url = $"/api/v2/movies/{movie.Id}";
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();

        using var year = new StringContent("""
            [{"op":"replace","path":"/movie/year","value":2026}]
            """, Encoding.UTF8, "application/json-patch+json");
        using var updated = await client.PatchAsync(url, year);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        await AssertRejectedAsync($$"""
            [
              {"op":"replace","path":"/movie/year","value":2027},
              {"op":"replace","path":"{{prefix}}/budgetAmount","value":500000}
            ]
            """);

        await AssertRejectedAsync($$"""
            [
              {"op":"replace","path":"/movie/year","value":2027},
              {"op":"replace","path":"{{prefix}}/synopsis","value":"First synopsis"},
              {"op":"replace","path":"{{prefix}}/languageId","value":{{source.Details!.LanguageId}}},
              {"op":"replace","path":"{{prefix}}/budgetAmount","value":500000},
              {"op":"replace","path":"{{prefix}}/currencyId","value":{{source.Details.Budget.CurrencyId}}}
            ]
            """);

        async Task AssertRejectedAsync(string operations)
        {
            using var body = new StringContent(operations, Encoding.UTF8, "application/json-patch+json");
            using var rejected = await client.PatchAsync(url, body);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>();
            var message = problem.GetProperty("errors").GetProperty("Details")[0].GetString();
            Assert.Contains($"PUT {url}/details", message);
            var unchanged = await client.GetFromJsonAsync<MovieDetailResponse>(url + "/details");
            Assert.Equal(2026, unchanged!.Movie.Year);
            Assert.Null(unchanged.Details);
            Assert.Equal(1, await Db.Set<Budget>().CountAsync());
        }
    }

    [Fact]
    public async Task NestedAndFlatPatchPathsApplyInOrderAndReturnSeparateObjects()
    {
        var movie = await CreateMovieAsync(movieKey: "m01", reviewCount: 1);
        var url = $"/api/v2/movies/{movie.Id}";
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        using var body = new StringContent("""
            [
              {"op":"replace","path":"/movie/title","value":"Edited"},
              {"op":"replace","path":"/budgetAmount","value":555},
              {"op":"replace","path":"/details/budgetAmount","value":777},
              {"op":"replace","path":"/details/synopsis","value":"Updated"}
            ]
            """, Encoding.UTF8, "application/json-patch+json");
        using var response = await client.PatchAsync(url, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Edited", json.GetProperty("movie").GetProperty("title").GetString());
        Assert.False(json.GetProperty("movie").TryGetProperty("budgetAmount", out _));
        Assert.Equal(777m, json.GetProperty("details").GetProperty("budgetAmount").GetDecimal());
        Assert.Equal("/movie/title", json.GetProperty("patchedFields")[0].GetString());
        var read = await client.GetFromJsonAsync<MovieDetailResponse>(url + "/details");
        Assert.Equal("Edited", read!.Movie.Title);
        Assert.Equal("Updated", read.Details!.Synopsis);
        Assert.Equal(777m, read.Details.BudgetAmount);
        Assert.Equal(movie.Reviews.Single().Id, Assert.Single(read.Reviews).Id);
    }
}
