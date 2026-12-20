using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.DTOs.Reports;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Core.Models;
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
    // Run the real startup and seed data, with a fresh fixture context for every request.
    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("JwtSettings:Secret", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("ConnectionStrings:MovieContext", Db.Database.GetConnectionString());
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<MovieContext>();
                services.AddScoped(_ => CreateContext());
            });
        });

    [Fact]
    public async Task ReadinessSucceedsWithoutLoginAfterStartup()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var response = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task LoginWithDevelopmentAccountAndUseTheTokenForSecureData()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var anonymous = await client.GetAsync("/api/securedata");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        using var incomplete = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin" });
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);
        foreach (var credentials in new[] { new { username = "admin", password = "wrong" },
                                            new { username = "unknown", password = "hemligt" } })
        {
            using var rejected = await client.PostAsJsonAsync("/api/auth/login", credentials);
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
            Assert.False((await rejected.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("token", out _));
        }

        using var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "hemligt" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True(login.Headers.CacheControl?.NoStore);
        var result = await login.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("token", Assert.Single(result.EnumerateObject()).Name);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", result.GetProperty("token").GetString());
        var data = await client.GetFromJsonAsync<SecureDataResponse>("/api/securedata");
        Assert.Equal("Grattis admin, du har nått en skyddad endpoint!", data!.Message);
    }

    [Fact]
    public async Task CreateMovieAddDetailsCastAndReviewsThenEditAndDelete()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost/api/v2/") });

        // Use existing lookup IDs exposed by the API, just as a client would.
        var catalogue = await client.GetFromJsonAsync<PagedResult<MovieSummaryDTO>>("movies?pageSize=100");
        var sample = catalogue!.Items.First(m => m.LanguageId != null && m.CurrencyId != null);
        var people = await client.GetFromJsonAsync<PagedResult<PersonDTO>>("persons?pageSize=2");
        Assert.Equal(2, people!.Items.Count);

        var genre = await CreateAsync<GenreDTO>(client, "genres", new { name = "Coastal mystery" });
        var input = new { title = "The Tide Clock", year = 2024, duration = 5700, country = "Sweden", genreId = genre.Id };
        var movie = await CreateAsync<MovieDTO>(client, "movies", input);
        Assert.True(movie.Id > 0);
        var url = $"movies/{movie.Id}";
        var detailsUrl = $"{url}/details";
        var initial = await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl);
        Assert.Null(initial!.Details);
        Assert.Empty(initial.Actors);
        Assert.Empty(initial.Reviews);

        string[] detailFields = ["synopsis", "languageId", "language", "budgetAmount", "currencyId", "currency"];
        var beforeDetails = await client.GetFromJsonAsync<JsonElement>(url);
        foreach (var field in detailFields)
            Assert.Equal(JsonValueKind.Null, beforeDetails.GetProperty(field).ValueKind);

        var details = new { synopsis = "A lighthouse keeper follows a missing tide.", sample.LanguageId,
            budgetAmount = 125000m, sample.CurrencyId };
        await ExpectAsync(client.PutAsJsonAsync(detailsUrl, details), HttpStatusCode.Created);

        var first = await CreateAsync<ActorDTO>(client, "actors/Create", new { name = "Mira", lastName = "Dahl" });
        var second = await CreateAsync<ActorDTO>(client, "actors/Create", new { name = "Leon", lastName = "Sund" });
        Assert.NotEqual(first.Id, second.Id);
        foreach (var actor in new[] { first, second })
            await ExpectAsync(client.PostAsync($"{url}/actors/{actor.Id}", null), HttpStatusCode.NoContent);

        var reviews = $"{url}/reviews";
        var high = await CreateAsync<ReviewDTO>(client, reviews,
            new { reviewerId = people.Items[0].Id, rating = 5, comment = "Loved the ending." });
        var low = await CreateAsync<ReviewDTO>(client, reviews,
            new { reviewerId = people.Items[1].Id, rating = 3, comment = "Slow start." });

        await CheckLookupAsync("", expectActors: false, expectReviews: true, expectDetails: true);
        await CheckLookupAsync("?withDetails=false", expectActors: false, expectReviews: true, expectDetails: false);
        foreach (var withActors in new[] { false, true })
        foreach (var withReviews in new[] { false, true })
        foreach (var withDetails in new[] { false, true })
        {
            var query = $"?withActors={withActors}&withReviews={withReviews}&withDetails={withDetails}";
            var lookup = await CheckLookupAsync(query, withActors, withReviews, withDetails);
            var page = await client.GetFromJsonAsync<JsonElement>(
                $"movies{query}&actor=Mira%20Dahl&genre=Coastal%20mystery&year=2024&title=The%20Tide%20Clock");
            Assert.Equal(1, page.GetProperty("totalItems").GetInt32());
            Assert.True(JsonElement.DeepEquals(lookup, Assert.Single(page.GetProperty("items").EnumerateArray())), query);
        }

        async Task<JsonElement> CheckLookupAsync(string suffix, bool expectActors, bool expectReviews, bool expectDetails)
        {
            var lookup = await client.GetFromJsonAsync<JsonElement>(url + suffix);
            Assert.Equal(input.country, lookup.GetProperty("country").GetString());
            Assert.Equal(genre.Name, lookup.GetProperty("genre").GetString());
            foreach (var field in detailFields)
                Assert.Equal(expectDetails, lookup.TryGetProperty(field, out _));
            if (expectDetails)
            {
                Assert.Equal(details.synopsis, lookup.GetProperty("synopsis").GetString());
                Assert.Equal(details.budgetAmount, lookup.GetProperty("budgetAmount").GetDecimal());
            }
            Assert.Equal(expectActors, lookup.TryGetProperty("actors", out var actors));
            Assert.Equal(expectReviews, lookup.TryGetProperty("reviews", out var activeReviews));
            if (expectActors)
                Assert.Equal(new[] { first.Id, second.Id }, actors.EnumerateArray().Select(a => a.GetProperty("id").GetInt32()));
            if (expectReviews)
                Assert.Equal(new[] { high.Id, low.Id }, activeReviews.EnumerateArray().Select(r => r.GetProperty("id").GetInt32()));
            return lookup;
        }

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
    }

    [Fact]
    public async Task CastReviewsOwnMovieThenYearChangesAndDeletionsRestoreArchivedReviews()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost/api/v2/") });

        var catalogue = await client.GetFromJsonAsync<PagedResult<MovieSummaryDTO>>("movies?pageSize=100");
        var sample = catalogue!.Items.First(m => m.LanguageId != null && m.CurrencyId != null);
        var genres = await client.GetFromJsonAsync<PagedResult<GenreDTO>>("genres?pageSize=100");
        var documentary = Assert.Single(genres!.Items, g => g.Name == "Documentary");
        var genre = await CreateAsync<GenreDTO>(client, "genres", new { name = "Island mystery" });
        var year = DateTime.UtcNow.Year;
        var movie = await CreateAsync<MovieDTO>(client, "movies", new
        {
            title = "The Vanishing Island", year, duration = 5400, genreId = genre.Id
        });
        var url = $"movies/{movie.Id}";
        var detailsUrl = $"{url}/details";
        var reviewsUrl = $"{url}/reviews";

        // PUT replaces the single details record. There is no POST for a second one.
        var details = new { synopsis = "An island disappears.", sample.LanguageId, sample.CurrencyId, budgetAmount = 250000m };
        await ExpectAsync(client.PutAsJsonAsync(detailsUrl, details), HttpStatusCode.Created);
        var revised = details with { synopsis = "An island disappears at high tide." };
        await ExpectAsync(client.PostAsJsonAsync(detailsUrl, revised), HttpStatusCode.MethodNotAllowed);
        Assert.Equal(details.synopsis, (await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl))!.Details!.Synopsis);
        await ExpectAsync(client.PutAsJsonAsync(detailsUrl, revised), HttpStatusCode.NoContent);
        Assert.Equal(revised.synopsis, (await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl))!.Details!.Synopsis);

        // The dataset supplies request values only. All IDs come from the API.
        var samples = new MovieFixtures().CreateReviews("IslandCast");
        Assert.Equal(13, samples.Count);
        var reviewers = samples.Select(r => r.Reviewer).Distinct().ToArray();
        Assert.Equal(2, reviewers.Length);
        var cast = new List<ActorDTO>();
        foreach (var person in reviewers)
        {
            var actor = await CreateAsync<ActorDTO>(client, "actors/Create", new { person.Name, person.LastName });
            await ExpectAsync(client.PostAsync($"{url}/actors/{actor.Id}", null), HttpStatusCode.NoContent);
            cast.Add(actor);
        }

        // Reviewers are people. Actor IDs and person IDs can differ.
        var people = await client.GetFromJsonAsync<PagedResult<PersonDTO>>("persons?pageSize=100");
        var reviewerIds = reviewers.ToDictionary(person => person, person => Assert.Single(people!.Items,
            p => p.Name == person.Name && p.LastName == person.LastName).Id);
        var remaining = new List<ReviewDTO>();
        await AddReviewsAsync(samples[..10]);
        await AssertVisibleAsync(10);
        await AddReviewsAsync(samples[10..11]);
        await AssertVisibleAsync(10);

        // Only the release year changes the review limit.
        await UpdateMovieAsync(documentary, year);
        await AssertVisibleAsync(10);
        await UpdateMovieAsync(documentary, year - 21);
        await AssertVisibleAsync(5);
        var nextInLine = remaining[^6];
        await DeleteNewestAsync();
        await AssertVisibleAsync(5);
        var restored = await client.GetFromJsonAsync<ReviewDTO>($"reviews/{nextInLine.Id}");
        Assert.Equivalent(nextInLine, restored);

        await UpdateMovieAsync(genre, year - 21);
        await AssertVisibleAsync(5);
        await UpdateMovieAsync(genre, year);
        await AssertVisibleAsync(10);
        await AddReviewsAsync(samples[11..]);
        await AssertVisibleAsync(10);
        await DeleteNewestAsync();
        await AssertVisibleAsync(10);

        // One review is still archived. The first deletion restores it, then the count falls.
        foreach (var expectedCount in new[] { 10, 9, 8, 7, 6 })
        {
            await DeleteNewestAsync();
            await AssertVisibleAsync(expectedCount);
        }

        await ExpectAsync(client.DeleteAsync($"genres/{genre.Id}"), HttpStatusCode.Conflict);
        await ExpectAsync(client.DeleteAsync($"actors/{cast[0].Id}"), HttpStatusCode.Conflict);
        await ExpectAsync(client.DeleteAsync(detailsUrl), HttpStatusCode.NoContent);
        await ExpectAsync(client.DeleteAsync(detailsUrl), HttpStatusCode.NotFound);
        var saved = await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl);
        Assert.Null(saved!.Details);
        Assert.Equal(cast.Select(a => a.Id).Order(), saved.Actors.Select(a => a.Id).Order());
        await AssertVisibleAsync(6);

        await ExpectAsync(client.DeleteAsync(url), HttpStatusCode.NoContent);
        await ExpectAsync(client.GetAsync(url), HttpStatusCode.NotFound);
        foreach (var review in remaining)
            await AssertUnavailableAsync(review.Id, "REVIEW_NOT_FOUND");
        foreach (var actor in cast)
            await ExpectAsync(client.DeleteAsync($"actors/{actor.Id}"), HttpStatusCode.OK);
        await ExpectAsync(client.DeleteAsync($"genres/{genre.Id}"), HttpStatusCode.NoContent);

        async Task UpdateMovieAsync(GenreDTO target, int releaseYear)
        {
            await ExpectAsync(client.PutAsJsonAsync(url, new
            {
                movie.Title, movie.Duration, year = releaseYear, genreId = target.Id
            }), HttpStatusCode.NoContent);
            var result = await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl);
            Assert.Equal(target.Name, result!.Movie.Genre);
            Assert.Equal(releaseYear, result.Movie.Year);
        }

        async Task AddReviewsAsync(IEnumerable<Review> batch)
        {
            foreach (var input in batch)
            {
                var person = input.Reviewer;
                var review = await CreateAsync<ReviewDTO>(client, reviewsUrl,
                    new { reviewerId = reviewerIds[person], rating = (int)input.Rating, input.Comment });
                Assert.Equal($"{person.Name} {person.LastName}", review.ReviewerName);
                Assert.Equal((int)input.Rating, review.Rating);
                Assert.Equal(input.Comment, review.Comment);
                remaining.Add(review);
            }
        }

        async Task DeleteNewestAsync()
        {
            var id = remaining[^1].Id;
            await ExpectAsync(client.DeleteAsync($"reviews/{id}"), HttpStatusCode.NoContent);
            await AssertUnavailableAsync(id, "REVIEW_NOT_FOUND");
            remaining.RemoveAt(remaining.Count - 1);
        }

        async Task AssertVisibleAsync(int count)
        {
            var expected = remaining.TakeLast(count).Select(r => r.Id).ToArray();
            var page = await client.GetFromJsonAsync<PagedResult<ReviewDTO>>($"{reviewsUrl}?pageSize=100");
            Assert.Equal(count, page!.TotalItems);
            Assert.Equal(expected, page.Items.Select(r => r.Id));
            var result = await client.GetFromJsonAsync<MovieDetailResponse>(detailsUrl);
            Assert.Equal(expected, result!.Reviews.Select(r => r.Id));
            foreach (var review in remaining.SkipLast(count))
                await AssertUnavailableAsync(review.Id, "REVIEW_ARCHIVED");
        }

        async Task AssertUnavailableAsync(int id, string code)
        {
            using var response = await client.GetAsync($"reviews/{id}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(code, problem.GetProperty("code").GetString());
        }
    }

    private static async Task<T> CreateAsync<T>(HttpClient client, string path, object payload)
    {
        using var response = await client.PostAsJsonAsync(path, payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task ExpectAsync(Task<HttpResponseMessage> request, HttpStatusCode expected)
    {
        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
    }
}
