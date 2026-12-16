using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.DTOs.Reports;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Data;
using MovieAPI.Presentation.Responses;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
[Trait("TestType", "HTTP")]
public class MovieLifecycleTests : DatabaseFixture
{
    [Fact]
    public async Task CreateMovieAddDetailsCastAndReviewsThenEditAndDelete()
    {
        // Run the real startup and seed data, with a fresh fixture context for every request.
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:MovieContext", Db.Database.GetConnectionString());
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<MovieContext>();
                services.AddScoped(_ => CreateContext());
            });
        });
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost/api/v2/") });

        // Use existing lookup IDs exposed by the API, just as a client would.
        var catalogue = await client.GetFromJsonAsync<PagedResult<MovieSummaryDTO>>("movies?pageSize=100");
        var sample = catalogue!.Items.First(m => m.LanguageId != null && m.CurrencyId != null);
        var people = await client.GetFromJsonAsync<PagedResult<PersonDTO>>("persons?pageSize=2");
        Assert.Equal(2, people!.Items.Count);

        var genre = await CreateAsync<GenreDTO>("genres", new { name = "Coastal mystery" });
        var input = new { title = "The Tide Clock", year = 2024, duration = 5700, country = "Sweden", genreId = genre.Id };
        var movie = await CreateAsync<MovieDTO>("movies", input);
        Assert.True(movie.Id > 0);
        var url = $"movies/{movie.Id}";
        var detailsUrl = $"{url}/details";
        var initial = await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl);
        Assert.Null(initial!.Details);
        Assert.Empty(initial.Actors);
        Assert.Empty(initial.Reviews);

        var details = new { synopsis = "A lighthouse keeper follows a missing tide.", sample.LanguageId,
            budgetAmount = 125000m, sample.CurrencyId };
        await ExpectAsync(client.PutAsJsonAsync(detailsUrl, details), HttpStatusCode.Created);

        var first = await CreateAsync<ActorDTO>("actors/Create", new { name = "Mira", lastName = "Dahl" });
        var second = await CreateAsync<ActorDTO>("actors/Create", new { name = "Leon", lastName = "Sund" });
        Assert.NotEqual(first.Id, second.Id);
        foreach (var actor in new[] { first, second })
            await ExpectAsync(client.PostAsync($"{url}/actors/{actor.Id}", null), HttpStatusCode.NoContent);

        var reviews = $"{url}/reviews";
        var high = await CreateAsync<ReviewDTO>(reviews,
            new { reviewerId = people.Items[0].Id, rating = 5, comment = "Loved the ending." });
        var low = await CreateAsync<ReviewDTO>(reviews,
            new { reviewerId = people.Items[1].Id, rating = 3, comment = "Slow start." });

        // Rejected writes must leave the movie and its relationships intact.
        await ExpectAsync(client.PostAsJsonAsync("movies", input), HttpStatusCode.Conflict);
        await ExpectAsync(client.PostAsync($"{url}/actors/{first.Id}", null), HttpStatusCode.Conflict);
        await ExpectAsync(client.DeleteAsync($"actors/{first.Id}"), HttpStatusCode.Conflict);
        await ExpectAsync(client.DeleteAsync($"genres/{genre.Id}"), HttpStatusCode.Conflict);
        await ExpectAsync(client.PostAsJsonAsync(reviews, new { reviewerId = people.Items[0].Id, rating = 6 }),
            HttpStatusCode.BadRequest);

        using var patch = new StringContent("""[{"op":"replace","path":"/year","value":2025}]""",
            Encoding.UTF8, "application/json-patch+json");
        await ExpectAsync(client.PatchAsync(url, patch), HttpStatusCode.OK);
        var saved = await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl);
        Assert.Equal(input.title, saved!.Movie.Title);
        Assert.Equal(2025, saved.Movie.Year);
        Assert.Equal(genre.Name, saved.Movie.Genre);
        Assert.Equal(details.synopsis, saved.Details!.Synopsis);
        Assert.Equal(details.budgetAmount, saved.Details.BudgetAmount);
        Assert.Equal(sample.Currency, saved.Details.Currency);
        Assert.Equal(sample.Language, saved.Details.Language);
        Assert.Equal(new[] { first.Id, second.Id }.Order(), saved.Actors.Select(a => a.Id).Order());
        Assert.Equal(new[] { high.Id, low.Id }.Order(), saved.Reviews.Select(r => r.Id).Order());
        var filtered = await client.GetFromJsonAsync<PagedResult<MovieSummaryDTO>>("movies?actor=Mira%20Dahl");
        Assert.Equal(movie.Id, Assert.Single(filtered!.Items).Id);
        var compact = await client.GetFromJsonAsync<MovieV3Response>($"/api/v3/movies/{movie.Id}");
        Assert.Equal(input.title, compact!.Title);
        Assert.Equal(2025, compact.ReleaseYear);
        var report = await client.GetFromJsonAsync<PagedResult<GenreReportDTO>>("reports/movies/average-ratings?pageSize=100");
        var row = Assert.Single(report!.Items, r => r.Genre.Id == genre.Id);
        Assert.Equal(1, row.MovieCount);
        Assert.Equal(2, row.ReviewCount);
        Assert.Equal(4d, row.AverageRating);

        await ExpectAsync(client.DeleteAsync($"reviews/{low.Id}"), HttpStatusCode.NoContent);
        await ExpectAsync(client.DeleteAsync(detailsUrl), HttpStatusCode.NoContent);
        var remaining = await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl);
        Assert.Null(remaining!.Details);
        Assert.Equal(2, remaining.Actors.Count);
        Assert.Equal(high.Id, Assert.Single(remaining.Reviews).Id);
        await ExpectAsync(client.DeleteAsync(url), HttpStatusCode.NoContent);
        await ExpectAsync(client.GetAsync(url), HttpStatusCode.NotFound);
        await ExpectAsync(client.GetAsync($"reviews/{high.Id}"), HttpStatusCode.NotFound);
        await ExpectAsync(client.DeleteAsync($"actors/{first.Id}"), HttpStatusCode.OK);
        await ExpectAsync(client.DeleteAsync($"actors/{second.Id}"), HttpStatusCode.OK);
        await ExpectAsync(client.DeleteAsync($"genres/{genre.Id}"), HttpStatusCode.NoContent);

        async Task<T> CreateAsync<T>(string path, object payload)
        {
            using var response = await client.PostAsJsonAsync(path, payload);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<T>())!;
        }
    }

    private static async Task ExpectAsync(Task<HttpResponseMessage> request, HttpStatusCode expected)
    {
        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
    }
}
