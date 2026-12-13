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
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Services;
using Xunit;

namespace MovieAPI.Tests;

public class V2ControllerTests
{
    [Theory]
    [InlineData("actors")]
    [InlineData("movies")]
    [InlineData("reviews")]
    [InlineData("genres")]
    [InlineData("persons")]
    public async Task EmptyCollectionsReturn200WithEmptyPage(string resource)
    {
        var work = new TestUnitOfWork
        {
            Actors = RepositoryStub.For<IActorRepository>((_, _) => Task.FromResult(new PagedResult<Actor>([], 0, 1, 10))),
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(new PagedResult<Movie>([], 0, 1, 10))),
            Reviews = RepositoryStub.For<IReviewRepository>((_, _) => Task.FromResult(new PagedResult<Review>([], 0, 1, 10))),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult(new PagedResult<Genre>([], 0, 1, 10))),
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult(new PagedResult<Person>([], 0, 1, 10)))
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
                return Task.FromResult(new PagedResult<Movie>([], 0, 1, 10));
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.GetAsync("/api/v2/movies?genre=Drama&year=2020&actor=Alex%20Rivera");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    public async Task WhitespaceOnlyTitleReturnsFieldValidationError(string method)
    {
        var movie = new Movie { Id = 7, Title = "Original", Year = 2020, GenreId = 1, Duration = 120 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetForUpdateAsync), name);
                return Task.FromResult<Movie?>(movie);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method),
            method == "POST" ? "/api/v2/movies" : "/api/v2/movies/7");
        request.Content = method == "PATCH"
            ? new StringContent("""[{"op":"replace","path":"/movie/title","value":"   "}]""",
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
    public async Task MovieResponseTrimsStoredTitleAndGenre()
    {
        var movie = new Movie { Id = 7, Title = "  The  Movie  ", Genre = new Genre { Name = " Drama " } };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult<Movie?>(movie))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/api/v2/movies/7");
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("The  Movie", body.RootElement.GetProperty("title").GetString());
        Assert.Equal("Drama", body.RootElement.GetProperty("genre").GetString());
        Assert.Equal("  The  Movie  ", movie.Title);
    }

    [Fact]
    public async Task InvalidGenreReturnsValidationProblemDetails()
    {
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult<Genre?>(null))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.PostAsJsonAsync("/api/v2/movies",
            new MovieCreateV2DTO { Title = "Example", Year = 2020, GenreId = 99, Duration = 120 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("GenreId", out _));
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task CreatedReviewLocationRetrievesCreatedReview()
    {
        Review? staged = null;
        var person = new Person { Id = 10, Name = "Alex", LastName = "Rivera" };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(true)),
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<Person?>(person))
        };
        work.Reviews = RepositoryStub.For<IReviewRepository>((name, args) =>
        {
            if (name == nameof(IReviewRepository.GetReviewsAsync))
                return Task.FromResult(new PagedResult<Review>([], 0, 1, 10));
            if (name == nameof(IReviewRepository.StageReviewAddition))
            {
                staged = (Review)args![0]!;
                work.PendingChanges = true;
                return null;
            }

            Assert.Equal(nameof(IReviewRepository.GetReviewAsync), name);
            return Task.FromResult(staged);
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
    public async Task GenreInUseReturns409ProblemDetails()
    {
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                Task.FromResult<Genre?>(new Genre { Id = 1, Name = "Drama" })),
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(true))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.DeleteAsync("/api/v2/genres/1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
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
    public async Task OnlyVersionTwoControllerRoutesAreRegistered()
    {
        await using var app = await StartApp(new TestUnitOfWork());
        var actions = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items;
        var routes = actions.Select(action => action.AttributeRouteInfo?.Template).ToList();
        Assert.All(routes, route => Assert.StartsWith("api/v2/", route));

        foreach (var route in new[]
        {
            "api/v2/actors", "api/v2/movies", "api/v2/reviews", "api/v2/genres", "api/v2/persons"
        })
        {
            Assert.Contains(routes, registered => string.Equals(route, registered, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void V2ControllersDependOnlyOnServiceManager()
    {
        foreach (var controller in new[]
        {
            typeof(ActorsV2Controller), typeof(MoviesV2Controller), typeof(ReviewsV2Controller),
            typeof(GenresV2Controller), typeof(PersonsV2Controller)
        })
        {
            var constructor = Assert.Single(controller.GetConstructors());
            var parameter = Assert.Single(constructor.GetParameters());
            Assert.Equal(typeof(IServiceManager), parameter.ParameterType);
        }
    }

    [Theory]
    [InlineData(10, 1_000_000, null)]
    [InlineData(10, 1_000_001, "BudgetAmount")]
    [InlineData(11, 1_000_000, "GenreId")]
    public async Task PutEnforcesInclusiveDocumentaryLimits(int actorCount, int amount, string? errorField)
    {
        var originalGenre = new Genre { Id = 1, Name = "Drama" };
        var movie = new Movie
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120, GenreId = originalGenre.Id, Genre = originalGenre,
            Details = new MovieDetails
            {
                Synopsis = "A drama", Language = new Languages { Name = "English" },
                Budget = new Budget { Amount = amount, Currency = new Currencies { Name = "SEK" } }
            },
            Actors = Enumerable.Range(1, actorCount)
                .Select(id => new Actor { Id = id, Person = new Person { Name = "Actor", LastName = id.ToString() } })
                .ToList()
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, _) => method switch
            {
                nameof(IMovieRepository.GetForUpdateAsync) => Task.FromResult<Movie?>(movie),
                nameof(IMovieRepository.GetFilteredAsync) => Task.FromResult(new PagedResult<Movie>([], 0, 1, 2)),
                _ => throw new InvalidOperationException(method)
            }),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                Task.FromResult<Genre?>(new Genre { Id = 2, Name = "Documentary" }))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var response = await client.PutAsJsonAsync("/api/v2/movies/7",
            new MovieUpdateDTO { Title = "Changed", Year = 2026, Duration = 180, GenreId = 2 });

        if (errorField is null)
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal((2, "Documentary"), (movie.GenreId, movie.Genre.Name));
            Assert.Equal(10, movie.Actors.Count);
            Assert.Equal(1_000_000m, movie.Details.Budget.Amount);
            Assert.Equal(1, work.SaveCalls);
            return;
        }

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty(errorField, out _));
        Assert.Same(originalGenre, movie.Genre);
        Assert.Equal((1, "Original", 2020, 120), (movie.GenreId, movie.Title, movie.Year, movie.Duration));
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [InlineData("/movie/duration", "150", HttpStatusCode.OK)]
    [InlineData("/movie/id", "150", HttpStatusCode.BadRequest)]
    [InlineData("/movie/year", "0", HttpStatusCode.BadRequest)]
    [InlineData("/details/languageId", "null", HttpStatusCode.BadRequest, "LanguageId", "Language ID is required.")]
    [InlineData("/details/currencyId", "null", HttpStatusCode.BadRequest, "CurrencyId", "Currency ID is required.")]
    [InlineData("/details/budgetAmount", "null", HttpStatusCode.BadRequest, "BudgetAmount", "Budget amount is required.")]
    [InlineData("/details/synopsis", "null", HttpStatusCode.BadRequest, "Synopsis", "Synopsis is required.")]
    [InlineData("/details/synopsis", "\"   \"", HttpStatusCode.BadRequest, "Synopsis", "Synopsis is required.")]
    [InlineData("/details/budgetAmount", "-1", HttpStatusCode.BadRequest, "BudgetAmount", "Budget amount cannot be negative.")]
    [InlineData("/details/budgetAmount", "100000000000000", HttpStatusCode.BadRequest, "BudgetAmount", "Budget amount cannot exceed 99,999,999,999,999.9999.")]
    [InlineData("/details/budgetAmount", "1.12345", HttpStatusCode.BadRequest, "BudgetAmount", "Budget amount can have at most four decimal places.")]
    public async Task PatchAppliesAllChangesOrNone(string path, string value, HttpStatusCode expected,
        string? errorField = null, string? errorMessage = null)
    {
        var movie = new Movie
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120, GenreId = 1,
            Genre = new Genre { Id = 1, Name = "Drama" },
            Details = new MovieDetails
            {
                Synopsis = "Original synopsis", LanguageId = 2, Language = new Languages { Id = 2, Name = "English" },
                Budget = new Budget { Amount = 100, CurrencyId = 3, Currency = new Currencies { Id = 3, Name = "SEK" } }
            }
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetForUpdateAsync), name);
                Assert.Equal(7, args![0]);
                return Task.FromResult<Movie?>(movie);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var body = new StringContent($$"""
            [
                {"op":"replace","path":"/details/synopsis","value":"New synopsis"},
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
        Assert.Equal(saved ? "New synopsis" : "Original synopsis", movie.Details.Synopsis);
        Assert.Equal(saved ? 150 : 120, movie.Duration);
        Assert.Equal("Original", movie.Title);
    }

    [Theory]
    [InlineData("/movie", """{"title":"Original","year":2024,"genreId":1,"duration":120}""", HttpStatusCode.BadRequest)]
    [InlineData("/movie/year", "2024", HttpStatusCode.OK)]
    public async Task PatchRejectsWholeMovieAndAllowsYearField(string path, string value, HttpStatusCode expected)
    {
        var movie = new Movie
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120,
            GenreId = 1, Genre = new Genre { Id = 1, Name = "Drama" }
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetForUpdateAsync), method);
                Assert.Equal(movie.Id, args![0]);
                return Task.FromResult<Movie?>(movie);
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
    public async Task PatchCanEditEveryFieldAndCreateMissingDetails()
    {
        var movie = new Movie { Id = 7, Title = "Original", GenreId = 1, Genre = new Genre { Id = 1, Name = "Drama" } };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, _) => method switch
            {
                nameof(IMovieRepository.GetForUpdateAsync) => Task.FromResult<Movie?>(movie),
                nameof(IMovieRepository.GetFilteredAsync) => Task.FromResult(
                    new MovieAPI.Core.Pagination.PagedResult<Movie>([], 0, 1, 2)),
                nameof(IMovieRepository.GetLanguageAsync) => Task.FromResult<Languages?>(new Languages { Id = 3, Name = "Swedish" }),
                nameof(IMovieRepository.GetCurrencyAsync) => Task.FromResult<Currencies?>(new Currencies { Id = 4, Name = "SEK" }),
                _ => throw new InvalidOperationException(method)
            }),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult<Genre?>(new Genre { Id = 2, Name = "Documentary" }))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var body = new StringContent("""
            [
                {"op":"replace","path":"/movie/title","value":"  New title  "},
                {"op":"replace","path":"/movie/year","value":2021},
                {"op":"replace","path":"/movie/duration","value":6000},
                {"op":"replace","path":"/movie/genreId","value":2},
                {"op":"replace","path":"/details/synopsis","value":"New synopsis"},
                {"op":"replace","path":"/details/languageId","value":3},
                {"op":"replace","path":"/details/budgetAmount","value":100.5},
                {"op":"replace","path":"/details/currencyId","value":4}
            ]
            """, System.Text.Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync("/api/v2/movies/7", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var confirmation = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var feedback = confirmation.RootElement;
        Assert.Equal("Movie updated.", feedback.GetProperty("message").GetString());
        var paths = feedback.GetProperty("patchedFields").EnumerateArray().Select(field => field.GetString()).ToArray();
        Assert.Equal(8, paths.Length);
        Assert.Contains("/details/synopsis", paths);
        Assert.Equal(7, feedback.GetProperty("movie").GetProperty("id").GetInt32());
        Assert.Equal(2021, feedback.GetProperty("movie").GetProperty("year").GetInt32());
        Assert.Equal(("New title", 2021, 6000, 2), (movie.Title, movie.Year, movie.Duration, movie.GenreId));
        Assert.NotNull(movie.Details);
        Assert.Equal(("New synopsis", 3, 100.5m, 4), (movie.Details.Synopsis, movie.Details.LanguageId,
            movie.Details.Budget.Amount, movie.Details.Budget.CurrencyId));
        Assert.Equal(1, work.SaveCalls);
    }

    [Theory]
    [InlineData(2, HttpStatusCode.OK)]
    [InlineData(3, HttpStatusCode.OK)]
    [InlineData(99, HttpStatusCode.BadRequest)]
    public async Task PatchResolvesOnlyTheFinalRequestedLanguage(int languageId, HttpStatusCode expected)
    {
        var movie = new Movie
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120, GenreId = 1,
            Genre = new Genre { Id = 1, Name = "Drama" },
            Details = new MovieDetails
            {
                Synopsis = "Original", LanguageId = 2, Language = new Languages { Id = 2, Name = "English" },
                Budget = new Budget { CurrencyId = 4, Currency = new Currencies { Id = 4, Name = "SEK" } }
            }
        };
        var lookups = new List<int>();
        var work = new TestUnitOfWork
        {
            PendingChanges = languageId != 2,
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                if (method == nameof(IMovieRepository.GetForUpdateAsync)) return Task.FromResult<Movie?>(movie);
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
                {"op":"replace","path":"/details/languageId","value":999},
                {"op":"replace","path":"/details/languageId","value":{{languageId}}}
            ]
            """, System.Text.Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync("/api/v2/movies/7", body);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(languageId == 2 ? Array.Empty<int>() : new[] { languageId }, lookups);
        Assert.Equal(languageId == 3 ? 3 : 2, movie.Details.LanguageId);
        Assert.Equal(languageId == 3 ? 1 : 0, work.SaveCalls);
    }

    [Theory]
    [InlineData(true, 1_000_000, HttpStatusCode.OK)]
    [InlineData(false, 1_000_000, HttpStatusCode.OK)]
    [InlineData(true, 1_000_001, HttpStatusCode.BadRequest)]
    [InlineData(false, 1_000_001, HttpStatusCode.BadRequest)]
    public async Task PatchChecksTheFinalGenreAndBudgetInEitherOrder(bool genreFirst, int amount, HttpStatusCode expected)
    {
        var movie = new Movie
        {
            Id = 7, Title = "Original", Year = 2020, Duration = 120, GenreId = 1,
            Genre = new Genre { Id = 1, Name = "Drama" },
            Details = new MovieDetails
            {
                Synopsis = "Original", LanguageId = 2, Language = new Languages { Id = 2, Name = "English" },
                Budget = new Budget { Amount = 2_000_000, CurrencyId = 3, Currency = new Currencies { Id = 3, Name = "SEK" } }
            }
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetForUpdateAsync), method);
                return Task.FromResult<Movie?>(movie);
            }),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                Task.FromResult<Genre?>(new Genre { Id = 2, Name = "Documentary" }))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        var genre = new { op = "replace", path = "/movie/genreId", value = 2 };
        var budget = new { op = "replace", path = "/details/budgetAmount", value = amount };
        var operations = genreFirst ? new[] { genre, budget } : new[] { budget, genre };
        using var body = new StringContent(JsonSerializer.Serialize(operations),
            System.Text.Encoding.UTF8, "application/json-patch+json");

        using var response = await client.PatchAsync("/api/v2/movies/7", body);

        Assert.Equal(expected, response.StatusCode);
        bool accepted = expected == HttpStatusCode.OK;
        Assert.Equal(accepted ? 2 : 1, movie.GenreId);
        Assert.Equal(accepted ? amount : 2_000_000, movie.Details.Budget.Amount);
        Assert.Equal(accepted ? 1 : 0, work.SaveCalls);
    }

    private static async Task<WebApplication> StartApp(IUnitOfwork work)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(work);
        builder.Services.AddScoped<IPersonService>(sp => sp.GetRequiredService<IServiceManager>().Persons);
        builder.Services.AddScoped<IActorService>(sp => sp.GetRequiredService<IServiceManager>().Actors);
        builder.Services.AddScoped<IMovieService>(sp => sp.GetRequiredService<IServiceManager>().Movies);
        builder.Services.AddScoped<IReviewService>(sp => sp.GetRequiredService<IServiceManager>().Reviews);
        builder.Services.AddScoped<IGenreService>(sp => sp.GetRequiredService<IServiceManager>().Genres);
        builder.Services.AddScoped<IServiceManager>(sp => ServiceManager.Create(sp.GetRequiredService<IUnitOfwork>()));
        builder.Services.AddControllers().AddApplicationPart(typeof(MoviesV2Controller).Assembly);
        var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }
}
