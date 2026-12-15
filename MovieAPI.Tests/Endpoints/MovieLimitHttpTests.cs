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
        if (actorCount == 10)
        {
            movie.Actors.Remove(movie.Actors.First());
            await Db.SaveChangesAsync();
        }
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(new UnitOfWork(request));
        using var client = app.GetTestClient();
        using var response = await client.PutAsJsonAsync($"/api/v2/movies/{movie.Id}", new MovieUpdateDTO
        {
            Title = "Changed", Year = 2026, Duration = 180, GenreId = documentary.GenreId,
            Synopsis = movie.Details!.Synopsis, LanguageId = movie.Details.LanguageId,
            CurrencyId = movie.Details.Budget.CurrencyId, BudgetAmount = amount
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
        var genre = new { op = "replace", path = "/genreId", value = documentary.GenreId };
        var budget = new { op = "replace", path = "/budgetAmount", value = amount };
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
