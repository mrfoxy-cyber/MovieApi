using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Diagnostics;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Presentation;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

public class V2ControllerTests
{
    [Fact]
    [Trait("Priority", "Critical")]
    public async Task MovieCreationReturnsAnnotationAndDetailErrorsTogetherBeforeLookingUpReferences()
    {
        var work = new TestUnitOfWork();
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var response = await client.PostAsJsonAsync("/api/v2/movies", new
        {
            title = " ", year = -1, duration = 120, synopsis = "Story", budgetAmount = -1
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var errors = json.GetProperty("errors").EnumerateObject().ToArray();
        Assert.Equal(["BudgetAmount", "CurrencyId", "Genre", "LanguageId", "Title", "Year"],
            errors.Select(e => e.Name).Order());
        Assert.All(errors, e => Assert.Single(e.Value.EnumerateArray()));
        Assert.Equal(0, work.SaveCalls);
    }

    private static TestUnitOfWork WithExistingMovie() => new()
    {
        Movies = RepositoryStub.For<IMovieRepository>((method, _) =>
        {
            if (method == nameof(IMovieRepository.GetSummaryAsync))
                return Task.FromResult<MovieDTO?>(new() { Id = 7, Title = "Original", GenreId = 1, Year = 2024, Duration = 120 });
            Assert.Equal(nameof(IMovieRepository.AnyAsync), method);
            return Task.FromResult(true);
        })
    };

    [Theory]
    [Trait("Priority", "Critical")]
    [InlineData("PUT", "movies/99")]
    [InlineData("PUT", "movies/99/details")]
    [InlineData("POST", "movies/99/reviews")]
    public async Task MissingMovieWinsOverInvalidFields(string method, string route)
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, _) =>
            {
                if (name == nameof(IMovieRepository.GetSummaryAsync)) return Task.FromResult<MovieDTO?>(null);
                Assert.Equal(nameof(IMovieRepository.AnyAsync), name);
                return Task.FromResult(false);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/v2/{route}")
        {
            Content = JsonContent.Create(new
            {
                title = " ", year = -1, rating = 9,
                synopsis = "", languageId = 0, budgetAmount = -1, currencyId = 0
            })
        };
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "Critical")]
    [InlineData("genres/99")]
    [InlineData("actors/99")]
    [InlineData("persons/99")]
    public async Task ValidUpdateReturnsNotFoundForMissingResource(string route)
    {
        var work = new TestUnitOfWork
        {
            Actors = RepositoryStub.For<IActorRepository>((_, _) => Task.FromResult<ActorDTO?>(null)),
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<PersonDTO?>(null)),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult<GenreDTO?>(null))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var response = await client.PutAsJsonAsync($"/api/v2/{route}", new { name = "Alex", lastName = "Rivera" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "Critical")]
    [InlineData("POST", "movies", "Title")]
    [InlineData("PUT", "movies/7", "Title")]
    [InlineData("POST", "genres", "Name")]
    [InlineData("PUT", "genres/7", "Name")]
    public async Task RequiredTextRejectsNullAndEmptyBeforeSaving(string method, string route, string field)
    {
        var work = WithExistingMovie();
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        foreach (var value in new string?[] { null, "", "   " })
        {
            var input = new Dictionary<string, object?>
            {
                [field] = value, ["Year"] = 2025, ["Duration"] = 120, ["GenreId"] = 1
            };
            using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/v2/{route}")
            {
                Content = JsonContent.Create(input)
            };
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
            Assert.Equal(0, work.SaveCalls);
        }
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData("actors/Create", "StageName", 200)]
    [InlineData("genres", "Name", 100)]
    [InlineData("movies", "Synopsis", 5000)]
    [InlineData("movies/7/reviews", "Comment", 2000)]
    public async Task OversizedTextReturnsAFieldErrorWithoutSaving(string route, string field, int limit)
    {
        var work = WithExistingMovie();
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        var input = new Dictionary<string, object?>
        {
            ["Name"] = "Alex", ["LastName"] = "Rivera", ["ReviewerId"] = 1, ["Rating"] = 5,
            ["Title"] = "Film", ["Year"] = 2025, ["Duration"] = 120, ["GenreId"] = 1
        };
        input[field] = new string('x', limit + 1);
        using var response = await client.PostAsJsonAsync($"/api/v2/{route}", input);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "High")]
    public async Task PatchRejectsOversizedSynopsisBeforeStagingChanges()
    {
        var movie = new MovieDTO { Id = 7, Title = "Film", Year = 2025, Duration = 120, GenreId = 1,
            Synopsis = "Original", LanguageId = 1, BudgetAmount = 100, CurrencyId = 1 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((method, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetSummaryAsync), method);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        var operations = new[] { new { op = "replace", path = "/synopsis", value = new string('x', 5001) } };
        using var body = new StringContent(JsonSerializer.Serialize(operations), System.Text.Encoding.UTF8,
            "application/json-patch+json");
        using var response = await client.PatchAsync("/api/v2/movies/7", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty("Synopsis", out _));
        Assert.Equal("Original", movie.Synopsis);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData("POST", "/api/v2/actors/Create", "Name")]
    [InlineData("POST", "/api/v2/actors/Create", "LastName")]
    [InlineData("PUT", "/api/v2/actors/3", "Name")]
    [InlineData("PUT", "/api/v2/actors/3", "LastName")]
    [InlineData("PUT", "/api/v2/persons/3", "Name")]
    [InlineData("PUT", "/api/v2/persons/3", "LastName")]
    public async Task PersonAndActorRequestsRequireBothNames(string method, string path, string field)
    {
        var work = new TestUnitOfWork();
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        var body = new Dictionary<string, object?> { ["Name"] = "Alex", ["LastName"] = "Rivera" };
        body[field] = "   ";
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(body) };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(result.RootElement.GetProperty("errors").TryGetProperty(field, out _));
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData("actors")]
    [InlineData("movies")]
    [InlineData("reviews")]
    [InlineData("genres")]
    [InlineData("persons")]
    public async Task EmptyCollectionsReturn200WithEmptyPage(string resource)
    {
        var work = new TestUnitOfWork
        {
            Actors = RepositoryStub.For<IActorRepository>((_, _) => Task.FromResult(new PagedResult<ActorDTO>([], 0, 1, 10))),
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(new PagedResult<MovieDTO>([], 0, 1, 10))),
            Reviews = RepositoryStub.For<IReviewRepository>((_, _) => Task.FromResult(new PagedResult<ReviewDTO>([], 0, 1, 10))),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult(new PagedResult<GenreDTO>([], 0, 1, 10))),
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult(new PagedResult<PersonDTO>([], 0, 1, 10)))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.GetAsync($"/api/v2/{resource}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(0, body.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(0, body.RootElement.GetProperty("totalItems").GetInt32());
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "Normal")]
    public async Task MovieQueryParametersReachRepository()
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetFilteredAsync), name);
                Assert.Equal("Drama", args![0]);
                Assert.Equal(2020, args[1]);
                Assert.Equal("Alex Rivera", args[2]);
                Assert.Equal("Example", args[3]);
                Assert.Equal(false, args[5]);
                Assert.Equal(true, args[6]);
                Assert.Equal(false, args[7]);
                return Task.FromResult(new PagedResult<MovieDTO>([], 0, 1, 10));
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.GetAsync("/api/v2/movies?genre=Drama&year=2020&actor=Alex%20Rivera&title=Example&withActors=false&withDetails=false");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData("movies")]
    [InlineData("actors")]
    [InlineData("genres")]
    [InlineData("persons")]
    [InlineData("reviews")]
    [InlineData("movies/7/reviews")]
    [InlineData("reports/genres/popular")]
    public async Task UnsupportedUrlVersionsDoNotReachRepositories(string resource)
    {
        await using var app = await StartApp(new TestUnitOfWork());
        using var client = app.GetTestClient();
        foreach (var version in new[] { 1, 3 })
        {
            using var response = await client.GetAsync($"/api/v{version}/{resource}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MovieSummaryOnlySendsTheSevenPublicFields(bool single)
    {
        var movie = new MovieDTO
        {
            Id = 7, Title = "Example", Year = 2024, Duration = 6000, Country = "Sweden",
            GenreId = 1, Genre = "Drama", Synopsis = "A story", BudgetAmount = 500_000m,
            ReviewLimitNotice = "Internal", Reviews = [new ReviewDTO { Id = 5, ReviewerName = "Sam" }]
        };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, _) => name switch
            {
                nameof(IMovieRepository.GetFilteredAsync) =>
                    Task.FromResult(new PagedResult<MovieDTO>([movie], 1, 1, 10)),
                nameof(IMovieRepository.GetDetailsAsync) => Task.FromResult<MovieDTO?>(movie),
                _ => throw new InvalidOperationException(name)
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        var path = single ? "/api/v2/movies/7" : "/api/v2/movies";
        var body = await client.GetFromJsonAsync<JsonElement>(
            path + "?withActors=false&withReviews=false&withDetails=false");

        if (!single)
            Assert.Equal(["currentPage", "items", "pageSize", "totalItems", "totalPages"],
                body.EnumerateObject().Select(p => p.Name).Order());
        var item = single ? body : body.GetProperty("items")[0];
        Assert.Equal(["country", "duration", "genre", "genreId", "id", "title", "year"],
            item.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Example", item.GetProperty("title").GetString());
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MovieListDefaultsMatchSingleMovieWithActors(bool hasRelations)
    {
        var movie = new MovieDTO
        {
            Id = 7, Title = "Example", Year = 2024, Duration = 6000, Country = "Sweden",
            GenreId = 1, Genre = "Drama", Synopsis = "A story",
            LanguageId = 2, Language = "English", BudgetAmount = 500_000m,
            CurrencyId = 3, Currency = "SEK",
            Actors = hasRelations ? [new ActorDTO { Id = 4, Name = "Alex", LastName = "Rivera" }] : [],
            Reviews = hasRelations ? [new ReviewDTO { Id = 5, ReviewerName = "Sam" }] : []
        };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, _) => name switch
            {
                nameof(IMovieRepository.GetFilteredAsync) =>
                    Task.FromResult(new PagedResult<MovieDTO>([movie], 1, 1, 10)),
                nameof(IMovieRepository.GetDetailsAsync) => Task.FromResult<MovieDTO?>(movie),
                _ => throw new InvalidOperationException(name)
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        using var listResponse = await client.GetAsync("/api/v2/movies");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        using var listBody = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        var item = listBody.RootElement.GetProperty("items")[0];
        Assert.Equal(7, item.GetProperty("id").GetInt32());
        Assert.Equal("A story", item.GetProperty("synopsis").GetString());
        Assert.Equal("Sweden", item.GetProperty("country").GetString());
        Assert.Equal("English", item.GetProperty("language").GetString());
        Assert.Equal(500_000m, item.GetProperty("budgetAmount").GetDecimal());
        Assert.Equal("SEK", item.GetProperty("currency").GetString());
        Assert.Equal(1, listBody.RootElement.GetProperty("totalItems").GetInt32());

        using var detailResponse = await client.GetAsync("/api/v2/movies/7?withActors=true");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        using var detailBody = JsonDocument.Parse(await detailResponse.Content.ReadAsStringAsync());
        Assert.True(JsonElement.DeepEquals(item, detailBody.RootElement));
        Assert.False(detailBody.RootElement.TryGetProperty("reviewLimitNotice", out _));
        Assert.Equal(["actors", "reviews"], detailBody.RootElement.EnumerateObject().Select(p => p.Name).TakeLast(2));
        var actors = detailBody.RootElement.GetProperty("actors");
        var reviews = detailBody.RootElement.GetProperty("reviews");
        Assert.Equal(hasRelations ? 1 : 0, actors.GetArrayLength());
        Assert.Equal(hasRelations ? 1 : 0, reviews.GetArrayLength());
        if (hasRelations)
        {
            Assert.Equal(4, actors[0].GetProperty("id").GetInt32());
            Assert.Equal(5, reviews[0].GetProperty("id").GetInt32());
        }
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    public async Task WhitespaceOnlyTitleReturnsFieldValidationError(string method)
    {
        var movie = new MovieDTO { Id = 7, Title = "Original", Year = 2020, GenreId = 1, Duration = 120 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                if (name == nameof(IMovieRepository.StageUpdateAsync)) { movie = (MovieDTO)args![0]!; return Task.CompletedTask; }
                Assert.Equal(nameof(IMovieRepository.GetSummaryAsync), name);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method),
            method == "POST" ? "/api/v2/movies" : "/api/v2/movies/7");
        request.Content = method == "PATCH"
            ? new StringContent("""[{"op":"replace","path":"/title","value":"   "}]""",
                System.Text.Encoding.UTF8, "application/json-patch+json")
            : JsonContent.Create(new { title = "   ", year = 2020, genreId = 1, duration = 120 });

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("Title", out _));
        Assert.Equal("Original", movie.Title);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "High")]
    public async Task MovieResponseTrimsStoredTitleAndGenre()
    {
        var movie = new MovieDTO { Id = 7, Title = "  The  Movie  ", Genre = " Drama " };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                if (name == nameof(IMovieRepository.StageUpdateAsync)) { movie = (MovieDTO)args![0]!; return Task.CompletedTask; }
                Assert.Equal(nameof(IMovieRepository.GetDetailsAsync), name);
                Assert.Equal(movie.Id, args![0]);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/api/v2/movies/7");
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("The  Movie", body.RootElement.GetProperty("title").GetString());
        Assert.Equal("Drama", body.RootElement.GetProperty("genre").GetString());
    }

    [Fact]
    [Trait("Priority", "High")]
    [Trait("TestType", "HTTP")]
    [Trait("BusinessRule", "BR-011")]
    [Trait("TestCase", "BR-011-T03")]
    public async Task InvalidGenreReturnsValidationProblemDetails()
    {
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult<GenreDTO?>(null))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.PostAsJsonAsync("/api/v2/movies",
            new MovieCreateDTO { Title = "Example", Year = 2020, GenreId = 99, Duration = 120 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("GenreId", out _));
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "High")]
    public async Task CreatedReviewLocationRetrievesCreatedReview()
    {
        ReviewDTO? staged = null;
        var person = new Person { Id = 10, Name = "Alex", LastName = "Rivera" };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(true)),
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<PersonDTO?>(
                new PersonDTO { Id = person.Id, Name = person.Name, LastName = person.LastName }))
        };
        work.Reviews = RepositoryStub.For<IReviewRepository>((name, args) =>
        {
            if (name == nameof(IReviewRepository.StageInsertAsync))
            {
                var request = Assert.IsType<ReviewWrite>(args![1]);
                Assert.Equal(7, args[0]);
                Assert.Equal(person.Id, request.ReviewerId);
                staged = new ReviewDTO
                {
                    ReviewerName = person.Name + " " + person.LastName,
                    Rating = request.Rating, Comment = request.Comment
                };
                work.PendingChanges = true;
                return Task.FromResult<Func<ReviewDTO>>(() => staged);
            }

            Assert.Equal(nameof(IReviewRepository.GetReviewAsync), name);
            return Task.FromResult<ReviewLookupResult>(new ReviewLookupResult.Active(staged!));
        });
        work.Save = () =>
        {
            staged!.Id = 42;
            return Task.FromResult(1);
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var created = await client.PostAsJsonAsync("/api/v2/movies/7/reviews",
            new ReviewCreateDTO { ReviewerId = 10, Rating = 4, Comment = "Enjoyed it" });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.EndsWith("/api/v2/reviews/42", created.Headers.Location!.ToString());
        var createdReview = await created.Content.ReadFromJsonAsync<ReviewDTO>();
        Assert.Equal(42, createdReview!.Id);
        var fetched = await client.GetFromJsonAsync<ReviewDTO>(created.Headers.Location);
        Assert.Equal(42, fetched!.Id);
        Assert.Equal("Alex Rivera", fetched.ReviewerName);
        Assert.Equal(1, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "High")]
    public async Task MissingMovieReturns404InsteadOfEmptyReviewList()
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(false))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.GetAsync("/api/v2/movies/999/reviews");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    [Trait("Priority", "High")]
    public async Task VersionedRoutesReportAliasesAndLabEndpointsAreRegistered()
    {
        await using var app = await StartApp(new TestUnitOfWork());
        var actions = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items;
        var routes = actions.Select(action => action.AttributeRouteInfo?.Template).ToList();
        var unversionedRoutes = new[]
        {
            "api/auth/login", "api/securedata",
            "api/reports/movies/top5pergenre", "api/reports/movies/average-ratings",
            "api/reports/actors/most-active", "api/reports/movies/longest-per-country",
            "api/reports/movies/with-most-reviews", "api/reports/genres/popular"
        };
        Assert.All(routes, route => Assert.True(
            route?.StartsWith("api/v{version:apiVersion}/", StringComparison.Ordinal) == true || unversionedRoutes.Contains(route)));
        Assert.All(unversionedRoutes, route => Assert.Contains(route, routes));

        foreach (var route in new[]
        {
            "api/v{version:apiVersion}/actors", "api/v{version:apiVersion}/movies",
            "api/v{version:apiVersion}/reviews", "api/v{version:apiVersion}/genres",
            "api/v{version:apiVersion}/persons"
        })
        {
            Assert.Contains(routes, registered => string.Equals(route, registered, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Theory]
    [Trait("Priority", "Normal")]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task ControllerTimingLogsActionsOnceAndKeepsOnlySuccessfulWritesInProduction(string environment)
    {
        var capture = new LogCapture(environment);
        var genre = new GenreDTO { Id = 7, Name = "PrivateGenre" };
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((method, _) => method switch
            {
                nameof(IGenreRepository.GetAllGenresAsync) => Task.FromResult(new PagedResult<GenreDTO>([genre], 1, 1, 10)),
                nameof(IGenreRepository.StageDeleteAsync) => Task.FromResult(false),
                nameof(IGenreRepository.StageInsert) => (Func<GenreDTO>)(() => genre),
                _ => throw new InvalidOperationException(method)
            })
        };
        await using var app = await StartApp(work, capture);
        using var client = app.GetTestClient();
        using var read = await client.GetAsync("/api/v2/genres?search=PrivateQuery");
        using var missing = await client.DeleteAsync("/api/v2/genres/99");
        using var created = await client.PostAsJsonAsync("/api/v2/genres", new { genre.Name });
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var actions = capture.Entries.Where(entry => entry.Fields.GetValueOrDefault("Category") is "Controller").ToList();
        Assert.All(actions, entry =>
        {
            entry.AssertStandardFields("Controller");
            Assert.Equal(nameof(GenresV2Controller), entry.Fields["SourceClass"]);
            Assert.True(Assert.IsType<double>(entry.Fields["ElapsedMs"]) >= 0);
            Assert.DoesNotContain("Private", entry.Message);
        });
        var write = Assert.Single(actions, entry => entry.Level == LogLevel.Information);
        Assert.Equal("CreateGenre", write.Fields["Operation"]);
        Assert.Equal("Succeeded", write.Fields["Outcome"]);
        Assert.Equal(201, write.Fields["StatusCode"]);
        Assert.Equal(genre.Id, write.Fields["Id"]);
        if (environment == "Production")
        {
            Assert.Single(actions);
            return;
        }

        Assert.Equal(3, actions.Count);
        Assert.Equal(LogLevel.Debug, actions[0].Level);
        Assert.Equal("GetGenres", actions[0].Fields["Operation"]);
        Assert.Equal(1, actions[0].Fields["Count"]);
        Assert.Equal(LogLevel.Debug, actions[1].Level);
        Assert.Equal(404, actions[1].Fields["StatusCode"]);
        Assert.Equal("NotFound", actions[1].Fields["Outcome"]);
    }

    [Fact]
    [Trait("Priority", "Normal")]
    public void TimedControllersDependOnlyOnServiceManager()
    {
        foreach (var controller in new[]
        {
            typeof(ActorsV2Controller), typeof(MoviesV2Controller), typeof(ReviewsV2Controller),
            typeof(GenresV2Controller), typeof(PersonsV2Controller), typeof(ReportsV2Controller)
        })
        {
            var constructor = Assert.Single(controller.GetConstructors());
            Assert.Equal(typeof(IServiceManager), Assert.Single(constructor.GetParameters()).ParameterType);
            Assert.True(controller.IsDefined(typeof(LogTimeAttribute), inherit: true));
        }
    }

    [Theory]
    [Trait("Priority", "Critical")]
    [InlineData("/duration", "150", HttpStatusCode.OK)]
    [InlineData("/id", "150", HttpStatusCode.BadRequest)]
    [InlineData("/movie/id", "150", HttpStatusCode.BadRequest)]
    [InlineData("/movie/budgetAmount", "150", HttpStatusCode.BadRequest)]
    [InlineData("/details/title", "\"Changed\"", HttpStatusCode.BadRequest)]
    [InlineData("/details", "null", HttpStatusCode.BadRequest)]
    [InlineData("/movie/actors/0/name", "\"Changed\"", HttpStatusCode.BadRequest)]
    [InlineData("/year", "0", HttpStatusCode.BadRequest)]
    [InlineData("/title", "null", HttpStatusCode.BadRequest, "Title", "Please enter a movie title.")]
    [InlineData("/languageId", "null", HttpStatusCode.BadRequest, "LanguageId", "Language ID is required.")]
    [InlineData("/currencyId", "null", HttpStatusCode.BadRequest, "CurrencyId", "Currency ID is required.")]
    [InlineData("/budgetAmount", "null", HttpStatusCode.BadRequest, "BudgetAmount", "Budget amount is required.")]
    [InlineData("/synopsis", "null", HttpStatusCode.BadRequest, "Synopsis", "Synopsis is required.")]
    [InlineData("/synopsis", "\"   \"", HttpStatusCode.BadRequest, "Synopsis", "Synopsis is required.")]
    [InlineData("/budgetAmount", "-1", HttpStatusCode.BadRequest, "BudgetAmount", "Budget amount cannot be negative.")]
    [InlineData("/budgetAmount", "100000000000000", HttpStatusCode.BadRequest, "BudgetAmount", "Budget amount cannot exceed 99,999,999,999,999.9999.")]
    [InlineData("/budgetAmount", "1.12345", HttpStatusCode.BadRequest, "BudgetAmount", "Budget amount can have at most four decimal places.")]
    public async Task PatchAppliesAllChangesOrNone(string path, string value, HttpStatusCode expected,
        string? errorField = null, string? errorMessage = null)
    {
        var movie = new MovieDTO
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120, GenreId = 1,
            Genre = "Drama",
            Synopsis = "Original synopsis", LanguageId = 2, Language = "English",
            BudgetAmount = 100, CurrencyId = 3, Currency = "SEK"
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                if (name == nameof(IMovieRepository.StageUpdateAsync)) { movie = (MovieDTO)args![0]!; return Task.CompletedTask; }
                if (name == nameof(IMovieRepository.LoadRelatedDataAsync)) return Task.CompletedTask;
                if (name == nameof(IMovieRepository.CountActiveReviewsAsync)) return Task.FromResult(0);
                Assert.Equal(nameof(IMovieRepository.GetSummaryAsync), name);
                Assert.Equal(7, args![0]);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var body = new StringContent($$"""
            [
                {"op":"replace","path":"/synopsis","value":"New synopsis"},
                {"op":"replace","path":"{{path}}","value":{{value}}}
            ]
            """, System.Text.Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync("/api/v2/movies/7", body);

        Assert.Equal(expected, response.StatusCode);
        if (errorField is not null)
        {
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var messages = problem.RootElement.GetProperty("errors").GetProperty(errorField);
            Assert.Equal(errorMessage, Assert.Single(messages.EnumerateArray()).GetString());
        }
        bool saved = expected == HttpStatusCode.OK;
        Assert.Equal(saved ? 1 : 0, work.SaveCalls);
        Assert.Equal(saved ? "New synopsis" : "Original synopsis", movie.Synopsis);
        Assert.Equal(saved ? 150 : 120, movie.Duration);
        Assert.Equal("Original", movie.Title);
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData("/movie", """{"title":"Original","year":2024,"genreId":1,"duration":120}""", HttpStatusCode.BadRequest)]
    [InlineData("/year", "2024", HttpStatusCode.OK)]
    public async Task PatchRejectsWholeMovieAndAllowsYearField(string path, string value, HttpStatusCode expected)
    {
        var movie = new MovieDTO
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120,
            GenreId = 1, Genre = "Drama"
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                if (method == nameof(IMovieRepository.StageUpdateAsync)) { movie = (MovieDTO)args![0]!; return Task.CompletedTask; }
                if (method == nameof(IMovieRepository.LoadRelatedDataAsync)) return Task.CompletedTask;
                if (method == nameof(IMovieRepository.CountActiveReviewsAsync)) return Task.FromResult(0);
                Assert.Equal(nameof(IMovieRepository.GetSummaryAsync), method);
                Assert.Equal(movie.Id, args![0]);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var body = new StringContent(
            $$"""[{"op":"replace","path":"{{path}}","value":{{value}}}]""",
            System.Text.Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync("/api/v2/movies/7", body);

        Assert.Equal(expected, response.StatusCode);
        bool accepted = expected == HttpStatusCode.OK;
        Assert.Equal(accepted ? 2024 : 2020, movie.Year);
        Assert.Equal(accepted ? 1 : 0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "High")]
    public async Task FlatPatchCanEditMovieAndExistingDetailsTogether()
    {
        var movie = new MovieDTO
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120, GenreId = 1, Genre = "Drama",
            Synopsis = "Original synopsis", LanguageId = 1, BudgetAmount = 100, CurrencyId = 2
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, args) => method switch
            {
                nameof(IMovieRepository.StageUpdateAsync) => Task.FromResult(movie = (MovieDTO)args![0]!),
                nameof(IMovieRepository.LoadRelatedDataAsync) => Task.CompletedTask,
                nameof(IMovieRepository.CountActiveReviewsAsync) => Task.FromResult(0),
                nameof(IMovieRepository.GetSummaryAsync) => Task.FromResult<MovieDTO?>(movie),
                nameof(IMovieRepository.GetLanguageAsync) => Task.FromResult<Languages?>(new Languages { Id = 3, Name = "Swedish" }),
                nameof(IMovieRepository.GetCurrencyAsync) => Task.FromResult<Currencies?>(new Currencies { Id = 4, Name = "SEK" }),
                _ => throw new InvalidOperationException(method)
            }),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult<GenreDTO?>(new GenreDTO { Id = 2, Name = "Documentary" }))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var body = new StringContent("""
            [
                {"op":"replace","path":"/title","value":"  New title  "},
                {"op":"replace","path":"/year","value":2021},
                {"op":"replace","path":"/duration","value":6000},
                {"op":"replace","path":"/genreId","value":2},
                {"op":"replace","path":"/synopsis","value":"New synopsis"},
                {"op":"replace","path":"/languageId","value":3},
                {"op":"replace","path":"/budgetAmount","value":100.5},
                {"op":"replace","path":"/currencyId","value":4}
            ]
            """, System.Text.Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync("/api/v2/movies/7", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var confirmation = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var feedback = confirmation.RootElement;
        Assert.Equal("Movie updated.", feedback.GetProperty("message").GetString());
        var paths = feedback.GetProperty("patchedFields").EnumerateArray().Select(field => field.GetString()).ToArray();
        Assert.Equal(8, paths.Length);
        Assert.Contains("/synopsis", paths);
        Assert.Equal(7, feedback.GetProperty("movie").GetProperty("id").GetInt32());
        Assert.Equal(2021, feedback.GetProperty("movie").GetProperty("year").GetInt32());
        Assert.False(feedback.GetProperty("movie").TryGetProperty("synopsis", out _));
        Assert.Equal("New synopsis", feedback.GetProperty("details").GetProperty("synopsis").GetString());
        Assert.Equal(("New title", 2021, 6000, 2), (movie.Title, movie.Year, movie.Duration, movie.GenreId));
        Assert.NotNull(movie.Synopsis);
        Assert.Equal(("New synopsis", 3, 100.5m, 4), (movie.Synopsis, movie.LanguageId,
            movie.BudgetAmount, movie.CurrencyId));
        Assert.Equal(1, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData(2, HttpStatusCode.OK)]
    [InlineData(3, HttpStatusCode.OK)]
    [InlineData(99, HttpStatusCode.BadRequest)]
    public async Task PatchResolvesOnlyTheFinalRequestedLanguage(int languageId, HttpStatusCode expected)
    {
        var movie = new MovieDTO
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120, GenreId = 1,
            Genre = "Drama",
            Synopsis = "Original", LanguageId = 2, Language = "English",
            BudgetAmount = 0, CurrencyId = 4, Currency = "SEK"
        };
        var lookups = new List<int>();
        var work = new TestUnitOfWork
        {
            PendingChanges = languageId != 2,
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                if (method == nameof(IMovieRepository.StageUpdateAsync)) { movie = (MovieDTO)args![0]!; return Task.CompletedTask; }
                if (method == nameof(IMovieRepository.LoadRelatedDataAsync)) return Task.CompletedTask;
                if (method == nameof(IMovieRepository.GetSummaryAsync)) return Task.FromResult<MovieDTO?>(movie);
                Assert.Equal(nameof(IMovieRepository.GetLanguageAsync), method);
                var requested = Assert.IsType<int>(args![0]);
                lookups.Add(requested);
                return Task.FromResult<Languages?>(requested == 3 ? new Languages { Id = 3, Name = "Swedish" } : null);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var body = new StringContent($$"""
            [
                {"op":"replace","path":"/languageId","value":999},
                {"op":"replace","path":"/languageId","value":{{languageId}}}
            ]
            """, System.Text.Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync("/api/v2/movies/7", body);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(languageId == 2 ? Array.Empty<int>() : new[] { languageId }, lookups);
        Assert.Equal(languageId == 3 ? 3 : 2, movie.LanguageId);
        Assert.Equal(languageId == 3 ? 1 : 0, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData("POST")]
    [InlineData("PUT")]
    public async Task MovieWriteRequestsMapEditableFieldsAndIgnoreResponseOnlyFields(string method)
    {
        var current = new MovieDTO
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120,
            GenreId = 1, Genre = "Drama",
            Actors = [new ActorDTO { Id = 4, Name = "Alex", LastName = "Rivera" }],
            Reviews = [new ReviewDTO { Id = 5, ReviewerName = "Sam" }]
        };
        MovieDTO? staged = null;
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                Task.FromResult<GenreDTO?>(new GenreDTO { Id = 1, Name = "Drama" })),
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                switch (name)
                {
                    case nameof(IMovieRepository.CountActiveReviewsAsync): return Task.FromResult(current.Reviews.Count);
                    case nameof(IMovieRepository.GetSummaryAsync):
                        return Task.FromResult<MovieDTO?>(current);
                    case nameof(IMovieRepository.GetLanguageAsync):
                        Assert.Equal(2, args![0]);
                        return Task.FromResult<Languages?>(new Languages { Id = 2, Name = "English" });
                    case nameof(IMovieRepository.GetCurrencyAsync):
                        Assert.Equal(3, args![0]);
                        return Task.FromResult<Currencies?>(new Currencies { Id = 3, Name = "SEK" });
                    case nameof(IMovieRepository.StageInsert):
                        staged = (MovieDTO)args![0]!;
                        Assert.Equal(0, staged.Id);
                        return (Func<int>)(() => staged!.Id);
                    case nameof(IMovieRepository.StageUpdateAsync):
                        staged = (MovieDTO)args![0]!;
                        return Task.CompletedTask;
                    default:
                        throw new InvalidOperationException(name);
                }
            })
        };
        work.Save = () =>
        {
            if (method == "POST") staged!.Id = 42;
            return Task.FromResult(1);
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method),
            method == "POST" ? "/api/v2/movies" : "/api/v2/movies/7")
        {
            Content = JsonContent.Create(new
            {
                title = " Changed ", year = 2024, duration = 6000, country = " Sweden ",
                genreId = 1, genre = " Drama ", synopsis = "A story", languageId = 2,
                budgetAmount = 500_000m, currencyId = 3,
                id = 999, language = "Fake language", currency = "Fake currency",
                actors = new[] { new { id = 999 } }, reviews = new[] { new { id = 999 } }
            })
        };
        using var response = await client.SendAsync(request);

        Assert.Equal(method == "POST" ? HttpStatusCode.Created : HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull(staged);
        Assert.Equal(method == "POST" ? 42 : 7, staged.Id);
        Assert.Equal(("Changed", 2024, 6000, "Sweden"), (staged.Title, staged.Year, staged.Duration, staged.Country));
        Assert.Equal((1, "Drama"), (staged.GenreId, staged.Genre));
        if (method == "POST")
        {
            Assert.Equal("A story", staged.Synopsis);
            Assert.Equal((2, "English", 3, "SEK", 500_000m),
                (staged.LanguageId, staged.Language, staged.CurrencyId, staged.Currency, staged.BudgetAmount));
        }
        else
        {
            Assert.Null(staged.Synopsis);
            Assert.Null(staged.BudgetAmount);
        }
        Assert.Equal(method == "POST" ? [] : new[] { 4 }, staged.Actors.Select(actor => actor.Id));
        Assert.Equal(method == "POST" ? [] : new[] { 5 }, staged.Reviews.Select(review => review.Id));
        Assert.Equal(1, work.SaveCalls);
        if (method == "POST")
        {
            var saved = await response.Content.ReadFromJsonAsync<MovieDTO>();
            Assert.Equal(42, saved!.Id);
            Assert.EndsWith("/api/v2/movies/42", response.Headers.Location!.ToString());
        }
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData(2, "year", "releaseYear")]
    [InlineData(3, "releaseYear", "year")]
    public async Task MovieVersionSelectsTheResponseContract(int version, string yearField, string absentField)
    {
        var movie = new MovieDTO { Id = 7, Title = "Lost in Time", Year = 2026 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetDetailsAsync), name);
                Assert.Equal(7, args![0]);
                Assert.Equal(false, args[1]);
                Assert.Equal(version == 2, args[2]);
                Assert.Equal(version == 2, args[3]);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync($"/api/v{version}/movies/7");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = body.RootElement;
        Assert.Equal(7, result.GetProperty("id").GetInt32());
        Assert.Equal("Lost in Time", result.GetProperty("title").GetString());
        Assert.Equal(2026, result.GetProperty(yearField).GetInt32());
        Assert.False(result.TryGetProperty(absentField, out _));
        if (version == 3)
            Assert.Equal(3, result.EnumerateObject().Count());
        else
        {
            Assert.False(result.TryGetProperty("actors", out _));
            Assert.True(result.TryGetProperty("reviews", out _));
        }
    }

    [Fact]
    [Trait("Priority", "High")]
    public async Task V3MovieReturnsNotFoundWhenMissing()
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetDetailsAsync), name);
                return Task.FromResult<MovieDTO?>(null);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/api/v3/movies/999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [Trait("Priority", "High")]
    [InlineData("GET", "movies/7/details", HttpStatusCode.NotFound)]
    [InlineData("PUT", "movies/7/details", HttpStatusCode.NotFound)]
    [InlineData("DELETE", "movies/7/details", HttpStatusCode.NotFound)]
    [InlineData("POST", "movies", HttpStatusCode.NotFound)]
    [InlineData("PUT", "movies/7", HttpStatusCode.BadRequest)]
    [InlineData("PATCH", "movies/7", HttpStatusCode.BadRequest)]
    [InlineData("DELETE", "movies/7", HttpStatusCode.BadRequest)]
    public async Task V2OnlyMovieActionsAreUnavailableInV3(string method, string resource, HttpStatusCode expectedStatus)
    {
        await using var app = await StartApp(new TestUnitOfWork());
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/v3/{resource}");
        using var response = await client.SendAsync(request);
        Assert.Equal(expectedStatus, response.StatusCode);
    }

    internal static async Task<WebApplication> StartApp(IUnitOfwork work, LogCapture? capture = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        capture?.Configure(builder.Logging);
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(work);
        builder.Services.AddScoped<IPersonService>(sp => sp.GetRequiredService<IServiceManager>().Persons);
        builder.Services.AddScoped<IActorService>(sp => sp.GetRequiredService<IServiceManager>().Actors);
        builder.Services.AddScoped<IMovieService>(sp => sp.GetRequiredService<IServiceManager>().Movies);
        builder.Services.AddScoped<IReviewService>(sp => sp.GetRequiredService<IServiceManager>().Reviews);
        builder.Services.AddScoped<IGenreService>(sp => sp.GetRequiredService<IServiceManager>().Genres);
        builder.Services.AddScoped<IServiceManager>(sp => ServiceManager.Create(sp.GetRequiredService<IUnitOfwork>()));
        builder.Services.AddControllers(options =>
            {
                options.Filters.Add<ControllerTimingFilter>();
                options.Filters.Add(new ResponseContractFilter());
            })
            .AddMovieJson().AddMovieWriteValidation()
            .AddApplicationPart(typeof(MoviesV2Controller).Assembly);
        builder.Services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new Asp.Versioning.ApiVersion(2, 0);
            options.AssumeDefaultVersionWhenUnspecified = true;
            options.ReportApiVersions = true;
            options.ApiVersionReader = new Asp.Versioning.UrlSegmentApiVersionReader();
        }).AddMvc();
        var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }
}
