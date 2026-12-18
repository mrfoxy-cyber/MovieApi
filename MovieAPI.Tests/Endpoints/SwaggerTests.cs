using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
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
    private static void VerifyBearerAuthentication(JsonElement document, int version)
    {
        Assert.False(document.TryGetProperty("security", out _));
        var components = document.GetProperty("components");
        if (version == 2)
        {
            var scheme = components.GetProperty("securitySchemes").GetProperty("Bearer");
            Assert.Equal("http", scheme.GetProperty("type").GetString());
            Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
            Assert.Equal("JWT", scheme.GetProperty("bearerFormat").GetString());
        }
        else
        {
            Assert.False(components.TryGetProperty("securitySchemes", out _));
        }

        var secured = (from path in document.GetProperty("paths").EnumerateObject()
                       from operation in path.Value.EnumerateObject()
                       where operation.Value.ValueKind == JsonValueKind.Object
                           && operation.Value.TryGetProperty("security", out _)
                       select (Path: path.Name, Method: operation.Name, Requirements: operation.Value.GetProperty("security")))
            .ToArray();
        if (version == 3)
        {
            Assert.Empty(secured);
            return;
        }

        var endpoint = Assert.Single(secured);
        Assert.Equal("/api/securedata", endpoint.Path);
        Assert.Equal("get", endpoint.Method);
        var requirement = Assert.Single(endpoint.Requirements.EnumerateArray());
        var bearer = Assert.Single(requirement.EnumerateObject());
        Assert.Equal("Bearer", bearer.Name);
        Assert.Empty(bearer.Value.EnumerateArray());
    }

    [Fact]
    public async Task SwaggerServesSeparateDocumentsAndTheMovieExamplesWork()
    {
        // Development startup seeds movies. Keep all requests in the fixture database.
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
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
            Assert.Contains("](/docs/project-map.html)", description);
            Assert.Contains("](/docs/add-business-rule.html)", description);
            Assert.Contains("/docs/business-rules#architecture", description);
            Assert.Contains("/docs/business-rules#fields", description);
            Assert.Contains("/docs/business-rules#errors", description);
            Assert.Contains("/docs/business-rules#write-path", description);
            Assert.Contains("/docs/business-rules#review-refresh", description);
            Assert.Contains("/docs/business-rules#review-policy", description);
            Assert.Contains("/docs/business-rules#implementation", description);
            if (version == 2)
            {
                Assert.Contains("/docs/business-rules#reports", description);
                Assert.Contains("src=\"/docs/validator-lifetimes.svg\"", description);
                Assert.Contains("src=\"/docs/write-path.svg\"", description);
                Assert.Contains("src=\"/docs/review-refresh.svg\"", description);
            }
            else
            {
                Assert.DoesNotContain("/docs/write-path.svg", description);
                Assert.DoesNotContain("/docs/validator-lifetimes.svg", description);
                Assert.DoesNotContain("/docs/review-refresh.svg", description);
            }
            var paths = document.GetProperty("paths");
            VerifyBearerAuthentication(document, version);
            var tags = document.GetProperty("tags").EnumerateArray().ToDictionary(
                tag => tag.GetProperty("name").GetString()!, tag => tag.GetProperty("description").GetString());
            string? GroupNote(string path)
            {
                var group = paths.GetProperty(path).GetProperty("get").GetProperty("tags")[0].GetString();
                return tags[group!];
            }
            var schemas = document.GetProperty("components").GetProperty("schemas");
            if (version == 2)
            {
                var lookupSchema = schemas.GetProperty("MovieLookupResponse");
                var listParameters = paths.GetProperty("/api/v2/movies").GetProperty("get")
                    .GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ToArray();
                foreach (var parameter in new[] { "withActors", "withReviews", "withDetails", "actor",
                             "stageName", "actorId", "personId" })
                    Assert.Contains(parameter, listParameters);
                Assert.DoesNotContain("reviewerId", listParameters);
                Assert.False(lookupSchema.GetProperty("properties").TryGetProperty("reviewLimitNotice", out _));
                foreach (var field in new[] { "actors", "reviews", "synopsis", "languageId", "language",
                             "budgetAmount", "currencyId", "currency" })
                {
                    Assert.True(lookupSchema.GetProperty("properties").TryGetProperty(field, out _));
                    if (lookupSchema.TryGetProperty("required", out var requiredFields))
                        Assert.DoesNotContain(field, requiredFields.EnumerateArray().Select(p => p.GetString()));
                }
                var details = schemas.GetProperty("MovieDetailResponse").GetProperty("properties");
                Assert.False(details.TryGetProperty("reviewLimitNotice", out _));
                foreach (var field in new[] { "movie", "details", "actors", "reviews" })
                    Assert.True(details.TryGetProperty(field, out _), field);
                Assert.True(schemas.TryGetProperty("MoviePatchResponse", out _));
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
                var compact = schemas.GetProperty("MovieV3Response").GetProperty("properties");
                Assert.Equal(new[] { "id", "releaseYear", "title" }, compact.EnumerateObject().Select(p => p.Name).Order());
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
        await VerifyDeveloperGuidesAsync(client, guide);
        Assert.Contains("id=\"architecture\"", guide);
        Assert.Contains("id=\"fields\"", guide);
        Assert.Contains("id=\"errors\"", guide);
        Assert.Contains("ThrowIfInvalid", guide);
        Assert.Contains("id=\"review-policy\"", guide);
        Assert.Contains("href=\"#review-policy\"", guide);
        VerifyImplementationDocs(guide);
        await VerifyDiagramAsync(client, guide, "validator-lifetimes",
            "UnitOfWork A", "UnitOfWork B", "MovieContext A", "MovieContext B",
            "Frontier A", "Frontier B", "ValidationService", "BusinessRuleValidator");
        await VerifyDiagramAsync(client, guide, "write-path",
            "ServiceInterceptor", "ServiceTransaction", "UnitOfWork", "ValidationService", "BusinessRuleValidator", "Return error", "Commit", "Roll back");
        await VerifyDiagramAsync(client, guide, "review-refresh",
            "ReviewRefreshService", "UnitOfWork.AfterSaveAsync", "RunScheduledReviewRefreshAsync",
            "ReviewRefresh.ApplyAsync", "ReviewRules.GetReviewLimit", "dbo.RefreshActiveReviews");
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
        Assert.True(v2.GetProperty("/api/auth/login").TryGetProperty("post", out _));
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

    private static async Task VerifyDeveloperGuidesAsync(HttpClient client, string catalogue)
    {
        string[] pages = ["project-map", "add-business-rule", "unit-of-work", "change-frontier", "rule-expressions", "review-visibility"];
        foreach (var page in pages)
        {
            var path = $"/docs/{page}.html";
            Assert.Contains($"href=\"{path}\"", catalogue);
            using var response = await client.GetAsync(path);
            response.EnsureSuccessStatusCode();
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains($"href=\"{page}.html\" aria-current=\"page\"", html);
            Assert.Contains("href=\"guides.css\"", html);
            foreach (var other in pages)
                Assert.Contains($"href=\"{other}.html\"", html);
            foreach (Match link in Regex.Matches(html, "href=\"business-rules#([^\"]+)\""))
                Assert.Contains($"id=\"{link.Groups[1].Value}\"", catalogue);
        }

        using var styles = await client.GetAsync("/docs/guides.css");
        styles.EnsureSuccessStatusCode();
        Assert.Equal("text/css", styles.Content.Headers.ContentType?.MediaType);
    }

    private static async Task VerifyDiagramAsync(HttpClient client, string guide, string name, params string[] labels)
    {
        var path = $"/docs/{name}.svg";
        Assert.Contains($"id=\"{name}\"", guide);
        Assert.Contains($"src=\"{path}\"", guide);
        using var diagram = await client.GetAsync(path);
        diagram.EnsureSuccessStatusCode();
        Assert.Equal("image/svg+xml", diagram.Content.Headers.ContentType?.MediaType);
        var svg = XDocument.Parse(await diagram.Content.ReadAsStringAsync());
        var text = svg.Descendants(XName.Get("text", "http://www.w3.org/2000/svg")).Select(t => t.Value).ToArray();
        foreach (var label in labels)
            Assert.Contains(text, line => line.Contains(label, StringComparison.Ordinal));
    }

    private static void VerifyImplementationDocs(string guide)
    {
        static string Normalize(string text) => Regex.Replace(text, @"\s+", " ").Trim();

        Assert.Contains("id=\"implementation\"", guide);
        Assert.DoesNotContain("#ctor", guide);
        Assert.DoesNotContain("component-InitialCreate", guide);
        foreach (var area in new[] { "Actor", "Genre", "Movie", "Person", "Review", "Report" })
        {
            VerifyComment("Data", area + "Repository", $"T:MovieAPI.Data.Repositories.{area}Repository", "remarks");
            VerifyComment("Services", area + "Service", $"T:MovieAPI.Services.{area}Service", "remarks");
        }
        foreach (var (assembly, type, member, element) in new[]
        {
            ("Exercise5", "ReviewRefreshService", "T:MovieAPI.BackgroundServices.ReviewRefreshService", "remarks"),
            ("Data", "ReportRepository", "P:MovieAPI.Data.Repositories.ReportRepository.Genres", "remarks"),
            ("Data", "UnitOfWork", "M:MovieAPI.Data.Repositories.UnitOfWork.SavePendingChangesAsync", "summary"),
            ("Data", "ChangeTrackerExtensions", "M:MovieAPI.Data.ChangeTracking.ChangeTrackerExtensions.CaptureChanges(Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker)", "summary"),
            ("Data", "TrackedChanges", "T:MovieAPI.Data.ChangeTracking.TrackedChanges", "summary"),
            ("Data", "ChangeFrontierBuilder", "T:MovieAPI.Data.ChangeTracking.ChangeFrontierBuilder", "summary"),
            ("Services", "ValidationService", "T:MovieAPI.Services.Validation.ValidationService", "summary"),
            ("Contracts", "IValidationService", "T:MovieAPI.Contracts.Validation.IValidationService", "summary"),
            ("Services", "BusinessRuleValidator", "T:MovieAPI.Services.BusinessRules.BusinessRuleValidator", "summary"),
            ("Data", "PendingChangesReader", "T:MovieAPI.Data.Repositories.PendingChangesReader", "summary"),
            ("Contracts", "IBusinessRuleValidator", "T:MovieAPI.Contracts.BusinessRules.IBusinessRuleValidator", "summary"),
            ("Contracts", "IUnitOfwork", "M:MovieAPI.Contracts.Repositories.IUnitOfwork.SaveChangesAsync", "summary"),
            ("Contracts", "IMovieWrite", "T:MovieAPI.Contracts.Repositories.IMovieWrite", "summary"),
            ("Contracts", "IMovieRepository", "T:MovieAPI.Contracts.Repositories.IMovieRepository", "summary"),
            ("Contracts", "IMovieService", "T:MovieAPI.Contracts.Services.IMovieService", "summary"),
            ("Contracts", "UnitOfWorkAttribute", "T:MovieAPI.Contracts.Services.UnitOfWorkAttribute", "summary")
        })
            VerifyComment(assembly, type, member, element);

        void VerifyComment(string assembly, string type, string member, string element)
        {
            var xml = XDocument.Load(Path.Combine(AppContext.BaseDirectory, $"MovieAPI.{assembly}.xml"));
            var source = xml.Descendants("member").Single(m => (string?)m.Attribute("name") == member);
            var expected = Normalize(source.Element(element)!.Value);
            var marker = $"id=\"component-{type}\"";
            Assert.Contains(marker, guide);
            var start = guide.IndexOf(marker, StringComparison.Ordinal);
            var end = guide.IndexOf("</details>", start, StringComparison.Ordinal);
            var section = Normalize(WebUtility.HtmlDecode(Regex.Replace(guide[start..end], "<[^>]+>", " ")));
            Assert.Contains(expected, section);
            Assert.Equal(section.IndexOf(expected, StringComparison.Ordinal), section.LastIndexOf(expected, StringComparison.Ordinal));
        }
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
