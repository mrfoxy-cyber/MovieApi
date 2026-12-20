using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Presentation.Responses;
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
    [Trait("BusinessRule", "BR-011")]
    [Trait("TestCase", "BR-011-T06")]
    public async Task DuplicateGenreNamesReturnConflictOnCreateAndRename()
    {
        const string url = "/api/v2/genres";
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        using var created = await client.PostAsJsonAsync(url, new { name = " Drama " });
        using var other = await client.PostAsJsonAsync(url, new { name = "Comedy" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        var drama = (await created.Content.ReadFromJsonAsync<GenreDTO>())!;
        var comedy = (await other.Content.ReadFromJsonAsync<GenreDTO>())!;
        Assert.Equal("Drama", drama.Name);

        using var duplicate = await client.PostAsJsonAsync(url, new { name = "drama" });
        using var rename = await client.PutAsJsonAsync($"{url}/{comedy.Id}", new { name = " DRAMA " });
        foreach (var response in new[] { duplicate, rename })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(ErrorMessages.GenreNameInUse, problem.GetProperty("detail").GetString());
        }

        using var recased = await client.PutAsJsonAsync($"{url}/{drama.Id}", new { name = "DRAMA" });
        Assert.Equal(HttpStatusCode.NoContent, recased.StatusCode);
        Assert.Equal(["DRAMA", "Comedy"], await Db.Genre.OrderBy(g => g.Id).Select(g => g.Name).ToArrayAsync());
    }

    [Theory]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T10")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    public async Task YearCorrectionArchivesThreeThenTheNextReviewArchivesOne(string method)
    {
        var movie = await CreateMovieAsync(reviewCount: 8);
        var ids = movie.Reviews.Select(r => r.Id).Order().ToArray();
        var reviewer = await PrepareReviewAsync("r09");
        var url = $"/api/v2/movies/{movie.Id}";
        var year = DateTime.UtcNow.Year - 21;
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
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

        Assert.Contains("Archived 3", notice);
        var savedJson = await client.GetFromJsonAsync<JsonElement>(url + "/details");
        Assert.False(savedJson.TryGetProperty("reviewLimitNotice", out _));
        var saved = savedJson.Deserialize<MovieDetailResponse>(JsonSerializerOptions.Web);
        Assert.Equal(year, saved!.Movie.Year);
        Assert.Equal(ids.Skip(3), saved.Reviews.Select(r => r.Id));
        Assert.Equal(8, await Db.Review.CountAsync());
        var oldestReviewer = movie.Reviews.Single(r => r.Id == ids[0]).ReviewerId;
        var byReviewer = $"/api/v2/movies?personId={oldestReviewer}&withActors=false";
        var archivedPage = await client.GetFromJsonAsync<JsonElement>(byReviewer);
        Assert.Equal(0, archivedPage.GetProperty("totalItems").GetInt32());

        var review = new ReviewCreateDTO { ReviewerId = reviewer.ReviewerId, Rating = 4 };
        using var created = await client.PostAsJsonAsync(url + "/reviews", review);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var added = await created.Content.ReadFromJsonAsync<ReviewDTO>();
        Assert.Equal(ids.Take(4), await Db.Review.Where(r => r.ArchivedAtUtc != null)
            .OrderBy(r => r.Id).Select(r => r.Id).ToArrayAsync());
        var expected = ids.Skip(4).Append(added!.Id);
        foreach (var endpoint in new[] { url + "/reviews", "/api/v2/reviews" })
        {
            var page = await client.GetFromJsonAsync<MovieAPI.Contracts.Pagination.PagedResult<ReviewDTO>>(endpoint);
            Assert.Equal(5, page!.TotalItems);
            Assert.Equal(expected, page.Items.Select(r => r.Id));
        }
        var archivedUrl = $"/api/v2/reviews/{ids[3]}";
        await AssertReviewUnavailableAsync(client, archivedUrl, "REVIEW_ARCHIVED");
        Assert.Equal(9, await Db.Review.CountAsync());

        using var deleted = await client.DeleteAsync($"/api/v2/reviews/{added.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await AssertReviewUnavailableAsync(client, $"/api/v2/reviews/{added.Id}", "REVIEW_NOT_FOUND");
        var reactivated = await client.GetFromJsonAsync<ReviewDTO>(archivedUrl);
        var original = Assert.Single(saved.Reviews, review => review.Id == ids[3]);
        Assert.Equal((original.Id, original.ReviewerName, original.Rating, original.Comment),
            (reactivated!.Id, reactivated.ReviewerName, reactivated.Rating, reactivated.Comment));
        var afterDelete = await client.GetFromJsonAsync<MovieDetailResponse>(url + "/details");
        Assert.Equal(ids.Skip(3), afterDelete!.Reviews.Select(r => r.Id));
        Assert.Equal(8, await Db.Review.CountAsync());

        // Moving back across the age boundary restores the remaining archived reviews.
        using var correction = new StringContent($$"""
            [{"op":"replace","path":"/movie/year","value":{{year + 1}}}]
            """, Encoding.UTF8, "application/json-patch+json");
        using var restored = await client.PatchAsync(url, correction);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        var result = await restored.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("Restored 3", result.GetProperty("reviewLimitNotice").GetString());
        Assert.Equal(ids, result.GetProperty("reviews").EnumerateArray().Select(r => r.GetProperty("id").GetInt32()));
        Assert.False(await Db.Review.AnyAsync(r => r.ArchivedAtUtc != null));
        var restoredPage = await client.GetFromJsonAsync<JsonElement>(byReviewer);
        Assert.Equal(movie.Id, Assert.Single(restoredPage.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
    }

    private static async Task AssertReviewUnavailableAsync(HttpClient client, string url, string code)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.False(problem.TryGetProperty("reviewerName", out _));
        Assert.False(problem.TryGetProperty("rating", out _));
        Assert.False(problem.TryGetProperty("comment", out _));
    }

    [Fact]
    [Trait("BusinessRule", "BR-010")]
    [Trait("TestCase", "BR-010-T02")]
    public async Task GenreInUseReturns409ProblemDetails()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();

        using var response = await client.DeleteAsync($"/api/v2/genres/{movie.GenreId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        Assert.NotNull(await Db.Genre.AsNoTracking().SingleOrDefaultAsync(g => g.Id == movie.GenreId));
    }

    [Fact]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T10")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T16")]
    public async Task GenreRenameReturnsBothLimitConflictsAndLeavesGenreUnchanged()
    {
        var movie = await CreateMovieAsync(movieKey: "m07");
        movie.Details!.Budget.Amount = 1_000_001m;
        await Db.SaveChangesAsync();
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();

        using var response = await client.PutAsJsonAsync($"/api/v2/genres/{movie.GenreId}", new { name = "Documentary" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var errors = body.GetProperty("errors");
        Assert.Single(errors.GetProperty("Actors").EnumerateArray());
        Assert.Single(errors.GetProperty("BudgetAmount").EnumerateArray());
        Assert.Equal("Drama", await Db.Genre.Select(g => g.Name).SingleAsync());
    }

    [Theory]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T03")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T02")]
    [InlineData(10, 1_000_000, null)]
    [InlineData(10, 1_000_001, "BudgetAmount")]
    [InlineData(11, 1_000_000, "GenreId")]
    [InlineData(11, 1_000_001, "GenreId")]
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
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        using var response = await client.PutAsJsonAsync($"/api/v2/movies/{movie.Id}", new MovieUpdateDTO
        {
            Title = "Changed", Year = 2026, Duration = 180, GenreId = documentary.GenreId
        });

        var saved = await TestPersistence.Movies(Db).GetDetailsAsync(movie.Id);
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
        var errors = body.GetProperty("errors");
        Assert.True(errors.TryGetProperty(errorField, out _));
        Assert.Equal(actorCount > 10, errors.TryGetProperty("GenreId", out _));
        Assert.Equal(amount > 1_000_000, errors.TryGetProperty("BudgetAmount", out _));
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
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        var genre = new { op = "replace", path = "/movie/genreId", value = documentary.GenreId };
        var budget = new { op = "replace", path = "/details/budgetAmount", value = amount };
        var operations = genreFirst ? new[] { genre, budget } : new[] { budget, genre };
        using var body = new StringContent(JsonSerializer.Serialize(operations), Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync($"/api/v2/movies/{movie.Id}", body);

        Assert.Equal(expected, response.StatusCode);
        var saved = await TestPersistence.Movies(Db).GetDetailsAsync(movie.Id);
        var accepted = expected == HttpStatusCode.OK;
        Assert.Equal(accepted ? documentary.GenreId : movie.GenreId, saved!.GenreId);
        Assert.Equal(accepted ? amount : movie.Details!.Budget.Amount, saved.BudgetAmount);
    }
}
