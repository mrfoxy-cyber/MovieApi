using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DTOs;
using MovieAPI.Data.Repositories;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
[Trait("TestType", "HTTP")]
public class MovieLimitHttpTests : DatabaseFixture
{
    [Theory]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T10")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    public async Task YearCorrectionKeepsReviewsAndWarnsUntilWithinLimit(string method)
    {
        var movie = await CreateMovieAsync(reviewCount: 6);
        var ids = movie.Reviews.Select(r => r.Id).Order().ToArray();
        var reviewer = await PrepareReviewAsync("r07");
        var url = $"/api/v2/movies/{movie.Id}";
        var year = DateTime.UtcNow.Year - 21;
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(new UnitOfWork(request));
        using var client = app.GetTestClient();
        string? notice;
        if (method == "PUT")
        {
            using var response = await client.PutAsJsonAsync(url, new MovieUpdateDTO
            {
                Title = movie.Title, Duration = movie.Duration, GenreId = movie.GenreId, Year = year
            });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            notice = Assert.Single(response.Headers.GetValues("X-Review-Limit-Notice"));
        }
        else
        {
            using var body = new StringContent($$"""
                [{"op":"replace","path":"/movie/year","value":{{year}}}]
                """, Encoding.UTF8, "application/json-patch+json");
            using var response = await client.PatchAsync(url, body);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            notice = json.GetProperty("reviewLimitNotice").GetString();
        }

        Assert.Contains("6 reviews", notice);
        Assert.Contains("limit of 5", notice);
        Assert.Contains("Older reviews may be deleted in the future", notice);
        var saved = await client.GetFromJsonAsync<MovieDetailDTO>(url + "/details");
        Assert.Equal(year, saved!.Movie.Year);
        Assert.Equal(ids, saved.Reviews.Select(r => r.Id).Order());
        Assert.Equal(notice, saved.ReviewLimitNotice);

        var review = new ReviewCreateDTO { ReviewerId = reviewer.ReviewerId, Rating = 4 };
        using var denied = await client.PostAsJsonAsync(url + "/reviews", review);
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        var problem = await denied.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(notice, problem.GetProperty("detail").GetString());
        Assert.Equal(ids, (await Db.GetReviewsAsync(movie.Id)).Select(r => r.Id).Order());

        using var deleted = await client.DeleteAsync($"/api/v2/reviews/{ids[0]}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var atLimit = await client.GetFromJsonAsync<JsonElement>(url);
        Assert.False(atLimit.TryGetProperty("reviewLimitNotice", out _));
        using var full = await client.PostAsJsonAsync(url + "/reviews", review);
        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);
        using var removed = await client.DeleteAsync($"/api/v2/reviews/{ids[1]}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var fifth = await client.PostAsJsonAsync(url + "/reviews", review);
        Assert.Equal(HttpStatusCode.Created, fifth.StatusCode);
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("BusinessRule", "BR-010")]
    [Trait("TestCase", "BR-010-T02")]
    public async Task GenreInUseReturns409ProblemDetails()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(new UnitOfWork(request));
        using var client = app.GetTestClient();

        using var response = await client.DeleteAsync($"/api/v2/genres/{movie.GenreId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        Assert.NotNull(await Db.Genre.AsNoTracking().SingleOrDefaultAsync(g => g.Id == movie.GenreId));
    }

    [Theory]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T03")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T02")]
    [InlineData(10, 1_000_000, null)]
    [InlineData(10, 1_000_001, "BudgetAmount")]
    [InlineData(11, 1_000_000, "GenreId")]
    public async Task PutEnforcesInclusiveDocumentaryLimits(int actorCount, int amount, string? errorField)
    {
        var movie = await CreateMovieAsync(movieKey: "m07");
        var documentary = await CreateMovieAsync(movieKey: "m08");
        // A metadata-only genre change must validate the budget already on the movie.
        movie.Details!.Budget.Amount = amount;
        if (actorCount == 10)
            movie.Actors.Remove(movie.Actors.First());
        await Db.SaveChangesAsync();
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(new UnitOfWork(request));
        using var client = app.GetTestClient();
        using var response = await client.PutAsJsonAsync($"/api/v2/movies/{movie.Id}", new MovieUpdateDTO
        {
            Title = "Changed", Year = 2026, Duration = 180, GenreId = documentary.GenreId
        });

        var saved = await new MovieRepository(Db).GetDetailsAsync(movie.Id);
        Assert.Equal(actorCount, saved!.Actors.Count);
        if (errorField is null)
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal((documentary.GenreId, "Documentary"), (saved.GenreId, saved.Genre));
            Assert.Equal(1_000_000m, saved.BudgetAmount);
            return;
        }

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("errors").TryGetProperty(errorField, out _));
        Assert.Equal((movie.GenreId, movie.Title, movie.Year, movie.Duration, movie.Details.Budget.Amount),
            (saved.GenreId, saved.Title, saved.Year, saved.Duration, saved.BudgetAmount));
    }

    [Theory]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T03")]
    [InlineData(true, 1_000_000, HttpStatusCode.OK)]
    [InlineData(false, 1_000_000, HttpStatusCode.OK)]
    [InlineData(true, 1_000_001, HttpStatusCode.BadRequest)]
    [InlineData(false, 1_000_001, HttpStatusCode.BadRequest)]
    public async Task PatchChecksTheFinalGenreAndBudgetInEitherOrder(bool genreFirst, int amount, HttpStatusCode expected)
    {
        var movie = await CreateMovieAsync(movieKey: "m04");
        var documentary = await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(new UnitOfWork(request));
        using var client = app.GetTestClient();
        var genre = new { op = "replace", path = "/movie/genreId", value = documentary.GenreId };
        var budget = new { op = "replace", path = "/details/budgetAmount", value = amount };
        var operations = genreFirst ? new[] { genre, budget } : new[] { budget, genre };
        using var body = new StringContent(JsonSerializer.Serialize(operations), Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync($"/api/v2/movies/{movie.Id}", body);

        Assert.Equal(expected, response.StatusCode);
        var saved = await new MovieRepository(Db).GetDetailsAsync(movie.Id);
        var accepted = expected == HttpStatusCode.OK;
        Assert.Equal(accepted ? documentary.GenreId : movie.GenreId, saved!.GenreId);
        Assert.Equal(accepted ? amount : movie.Details!.Budget.Amount, saved.BudgetAmount);
    }
}
