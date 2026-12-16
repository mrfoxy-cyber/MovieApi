using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MovieAPI.Data;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[Trait("Priority", "High")]
[Trait("Category", "Integration")]
[Trait("TestType", "HTTP")]
public class SwaggerTests : DatabaseFixture
{
    [Fact]
    public async Task SwaggerServesSeparateDocumentsAndTheMovieExamplesWork()
    {
        // Development startup seeds movies. Keep all requests in the fixture database.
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
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var index = await client.GetStringAsync("/swagger/index.html");
        Assert.Contains("swagger-ui", index);
        var config = await client.GetStringAsync("/swagger/index.js");

        async Task<JsonElement> GetPathsAsync(int version)
        {
            var url = $"/openapi/v{version}.json";
            Assert.Contains(url, config);
            var document = await client.GetFromJsonAsync<JsonElement>(url);
            var info = document.GetProperty("info");
            Assert.Equal($"{version}.0", info.GetProperty("version").GetString());
            var description = info.GetProperty("description").GetString();
            Assert.Contains("](/docs/business-rules)", description);
            Assert.Contains("/docs/business-rules#write-path", description);
            if (version == 2)
            {
                Assert.Contains("/docs/business-rules#reports", description);
                Assert.Contains("src=\"/docs/write-path.svg\"", description);
            }
            else
                Assert.DoesNotContain("/docs/write-path.svg", description);
            var paths = document.GetProperty("paths");
            var tags = document.GetProperty("tags").EnumerateArray().ToDictionary(
                tag => tag.GetProperty("name").GetString()!, tag => tag.GetProperty("description").GetString());
            string? GroupNote(string path)
            {
                var group = paths.GetProperty(path).GetProperty("get").GetProperty("tags")[0].GetString();
                return tags[group!];
            }
            if (version == 2)
            {
                var schemas = document.GetProperty("components").GetProperty("schemas");
                foreach (var name in new[] { "MovieCreateDTO", "MovieUpdateDTO" })
                {
                    var schema = schemas.GetProperty(name);
                    var required = schema.GetProperty("required").EnumerateArray().Select(p => p.GetString()).Order();
                    Assert.Equal(new[] { "duration", "title", "year" }, required);
                    var fields = schema.GetProperty("properties");
                    Assert.Contains("Optional", fields.GetProperty("country").GetProperty("description").GetString());
                    Assert.Contains("if you supply genreId", fields.GetProperty("genre").GetProperty("description").GetString());
                    Assert.Contains("if you supply genre", fields.GetProperty("genreId").GetProperty("description").GetString());
                }
                Assert.Contains("10 actors by default", GroupNote("/api/v2/actors"));
                Assert.Contains("before deleting", GroupNote("/api/v2/genres"));
                Assert.Contains("Movie PUT preserves details", GroupNote("/api/v2/movies"));
                Assert.Contains("Only GET and PUT", GroupNote("/api/v2/persons"));
                Assert.Contains("include archived ratings", GroupNote("/api/v2/reports/movies/average-ratings"));
                Assert.Contains("5 for movies older than 20 years", GroupNote("/api/v2/reviews"));
            }
            else
            {
                Assert.Single(tags);
                Assert.Contains("V3 is read-only", GroupNote("/api/v3/movies/{id}"));
            }
            var lookup = paths.GetProperty($"/api/v{version}/movies/{{id}}").GetProperty("get");
            Assert.False(string.IsNullOrWhiteSpace(lookup.GetProperty("summary").GetString()));
            var responses = lookup.GetProperty("responses");
            Assert.True(responses.GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _));
            var problem = responses.GetProperty("406").GetProperty("content").GetProperty("application/problem+json");
            Assert.Equal("#/components/schemas/ProblemDetails", problem.GetProperty("schema").GetProperty("$ref").GetString());
            Assert.True(document.GetProperty("components").GetProperty("schemas").TryGetProperty("ProblemDetails", out _));
            return paths;
        }

        // Request both versions before either document has been initialized.
        var documents = await Task.WhenAll(GetPathsAsync(2), GetPathsAsync(3));
        var guide = await client.GetStringAsync("/docs/business-rules");
        Assert.Contains("id=\"write-path\"", guide);
        Assert.Contains("src=\"/docs/write-path.svg\"", guide);
        using var diagram = await client.GetAsync("/docs/write-path.svg");
        diagram.EnsureSuccessStatusCode();
        Assert.Equal("image/svg+xml", diagram.Content.Headers.ContentType?.MediaType);
        var svg = await diagram.Content.ReadAsStringAsync();
        Assert.Contains("ServiceInterceptor", svg);
        Assert.Contains("UnitOfWork", svg);
        Assert.Contains("BusinessRuleValidator", svg);
        Assert.Contains("Commit", svg);
        Assert.Contains("Roll back", svg);
        Assert.Contains("id=\"reports\"", guide);
        Assert.Contains("(5 + 1 + 1 + 1) / 4 = 2", guide);
        Assert.Contains("id=\"settings\"", guide);
        Assert.Contains("id=\"transactions\"", guide);
        Assert.Contains("id=\"scale\"", guide);
        Assert.Contains("id=\"BR-003-T27\"", guide);
        Assert.Contains("id=\"BR-003-T28\"", guide);
        Assert.Contains("ReportCalculationTests.cs", guide);
        Assert.Contains("RefreshActiveReviews.sql", guide);
        Assert.DoesNotContain("No matching test found", guide);
        var v2 = documents[0];
        var v3 = documents[1];
        await VerifyMovieExamplesAsync(client, v2);
        Assert.True(v2.TryGetProperty("/api/reports/movies/top5pergenre", out _));
        var averages = v2.GetProperty("/api/v2/reports/movies/average-ratings").GetProperty("get");
        Assert.Contains("including archived reviews", averages.GetProperty("description").GetString());
        Assert.DoesNotContain(v2.EnumerateObject(), path => path.Name.StartsWith("/api/v3/"));
        Assert.All(v3.EnumerateObject(), path => Assert.StartsWith("/api/v3/", path.Name));

        var review404 = v2.GetProperty("/api/v2/reviews/{id}").GetProperty("get")
            .GetProperty("responses").GetProperty("404");
        var description = review404.GetProperty("description").GetString();
        var examples = review404.GetProperty("content").GetProperty("application/problem+json").GetProperty("examples");
        foreach (var (name, code) in new[] { ("Archived", "REVIEW_ARCHIVED"), ("Missing", "REVIEW_NOT_FOUND") })
        {
            Assert.Contains(code, description);
            var value = examples.GetProperty(name).GetProperty("value");
            Assert.Equal(404, value.GetProperty("status").GetInt32());
            Assert.Equal(code, value.GetProperty("code").GetString());
        }

        var body = v2.GetProperty("/api/v2/movies/{id}").GetProperty("patch").GetProperty("requestBody");
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("description").GetString()));
        const string mediaType = "application/json-patch+json";
        var example = body.GetProperty("content").GetProperty(mediaType).GetProperty("example");
        var year = example[0].GetProperty("value").GetInt32();
        var movieId = await Db.MovieMetadata.Where(m => m.Year != year).Select(m => m.Id).FirstAsync();
        using var payload = new StringContent(example.GetRawText(), Encoding.UTF8, mediaType);
        using var result = await client.PatchAsync($"/api/v2/movies/{movieId}", payload);
        result.EnsureSuccessStatusCode();
        var movie = await client.GetFromJsonAsync<JsonElement>($"/api/v3/movies/{movieId}");
        Assert.Equal(year, movie.GetProperty("releaseYear").GetInt32());

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v2/movies/{movieId}");
        request.Headers.Accept.ParseAdd("text/plain");
        using var unsupported = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotAcceptable, unsupported.StatusCode);
        Assert.Equal("application/problem+json", unsupported.Content.Headers.ContentType?.MediaType);
    }

    private static async Task VerifyMovieExamplesAsync(HttpClient client, JsonElement paths)
    {
        const string url = "/api/v2/movies";
        var body = paths.GetProperty(url).GetProperty("post").GetProperty("requestBody");
        Assert.Contains("omit all four", body.GetProperty("description").GetString());
        var examples = body.GetProperty("content").GetProperty("application/json").GetProperty("examples");
        foreach (var (name, withDetails) in new[] { ("Movie only", false), ("Movie with optional details", true) })
        {
            var input = examples.GetProperty(name).GetProperty("value");
            foreach (var field in new[] { "synopsis", "languageId", "budgetAmount", "currencyId" })
                Assert.Equal(withDetails, input.TryGetProperty(field, out _));

            using var response = await client.PostAsJsonAsync(url, input);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var created = await response.Content.ReadFromJsonAsync<JsonElement>();
            var id = created.GetProperty("id").GetInt32();
            var movie = await client.GetFromJsonAsync<JsonElement>($"{url}/{id}/details");
            Assert.Equal(withDetails ? JsonValueKind.Object : JsonValueKind.Null, movie.GetProperty("details").ValueKind);
        }
    }
}
