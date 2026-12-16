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
    public async Task SwaggerServesSeparateDocumentsAndTheMoviePatchExampleWorks()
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
            Assert.Contains("/docs/business-rules", info.GetProperty("description").GetString());
            var paths = document.GetProperty("paths");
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
        var v2 = documents[0];
        var v3 = documents[1];
        Assert.True(v2.TryGetProperty("/api/reports/movies/top5pergenre", out _));
        Assert.DoesNotContain(v2.EnumerateObject(), path => path.Name.StartsWith("/api/v3/"));
        Assert.All(v3.EnumerateObject(), path => Assert.StartsWith("/api/v3/", path.Name));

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
}
