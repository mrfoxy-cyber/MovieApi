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
    public async Task EmptyCollectionsReturn200WithEmptyArray(string resource)
    {
        var work = new TestUnitOfWork
        {
            Actors = RepositoryStub.For<IActorRepository>((_, _) => Task.FromResult<IEnumerable<Actor>>([])),
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult<IEnumerable<Movie>>([])),
            Reviews = RepositoryStub.For<IReviewRepository>((_, _) => Task.FromResult<IEnumerable<Review>>([])),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult<IEnumerable<Genre>>([])),
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<IEnumerable<Person>>([]))
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.GetAsync($"/api/v2/{resource}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync());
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
                return Task.FromResult<IEnumerable<Movie>>([]);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();

        var response = await client.GetAsync("/api/v2/movies?genre=Drama&year=2020&actor=Alex%20Rivera");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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
            new MovieCreateDTO { Title = "Example", Year = 2020, GenreId = 99, Duration = 120 });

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
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<Person?>(person)),
            Reviews = RepositoryStub.For<IReviewRepository>((name, args) =>
            {
                if (name == nameof(IReviewRepository.StageReviewAddition))
                {
                    staged = (Review)args![0]!;
                    return null;
                }

                Assert.Equal(nameof(IReviewRepository.GetReviewAsync), name);
                return Task.FromResult(staged);
            })
        };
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
    public async Task LegacyAndVersionedRoutesAreBothRegistered()
    {
        await using var app = await StartApp(new TestUnitOfWork());
        var actions = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items;
        var routes = actions.Select(action => action.AttributeRouteInfo?.Template).ToList();

        foreach (var route in new[]
        {
            "api/actors", "api/movies", "api/movies/experiments/add", "api/reviews/{id:int}",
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

    private static async Task<WebApplication> StartApp(IUnitOfwork work)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(work);
        builder.Services.AddScoped<IPersonService, PersonService>();
        builder.Services.AddScoped<IActorService, ActorService>();
        builder.Services.AddScoped<IMovieService, MovieService>();
        builder.Services.AddScoped<IReviewService, ReviewService>();
        builder.Services.AddScoped<IGenreService, GenreService>();
        builder.Services.AddScoped<IServiceManager, ServiceManager>();
        builder.Services.AddControllers().AddApplicationPart(typeof(MoviesV2Controller).Assembly);
        var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }
}
