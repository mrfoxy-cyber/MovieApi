using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Presentation.Responses;
using MovieAPI.Tests.TestDoubles;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Contracts.ServiceResults;
using System.Text.Json;
using Xunit;

namespace MovieAPI.Tests.Controllers;

[Trait("Priority", "Normal")]
public class MoviesV2ControllerTests
{
    private static MoviesV2Controller CreateController(IMovieService service) =>
        new(new ControllerTestServices { Movies = service }, NullLogger<MoviesV2Controller>.Instance);

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task ControllerLoggingFiltersLookupsButKeepsSuccessfulWrites(string environment, bool expectDebug)
    {
        var capture = new LogCapture(environment);
        using var factory = LoggerFactory.Create(capture.Configure);
        var logger = factory.CreateLogger<MoviesV2Controller>();
        var lookup = ControllerTestServices.Returns<IMovieService, MovieDTO?>(
            nameof(IMovieService.GetMovieByIdAsync), null, 7, false, true, true);
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = lookup }, logger);

        await controller.GetMovie(7);

        Assert.Equal(expectDebug, capture.Entries.Count > 0);
        Assert.All(capture.Entries, entry => Assert.Equal(LogLevel.Debug, entry.Level));
        capture.Entries.Clear();

        var delete = ControllerTestServices.Returns<IMovieService, ServiceResult<bool>>(
            nameof(IMovieService.DeleteMovieAsync), ServiceResult<bool>.Success(true), 7);
        controller = new MoviesV2Controller(new ControllerTestServices { Movies = delete }, logger);
        await controller.DeleteMovie(7);

        Assert.Contains(capture.Entries, entry => entry.Level == LogLevel.Information);
    }

    [Fact]
    public async Task GetMoviesReturnsRequestedPage()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 3 };
        var item = new MovieDTO { Id = 7, Title = "Example" };
        var page = new PagedResult<MovieDTO>([item], 4, 2, 3);
        var service = ControllerTestServices.Returns<IMovieService, PagedResult<MovieDTO>>(
            nameof(IMovieService.GetMoviesAsync), page, "Drama", 2024, "Alex Rivera", "Example", paging,
            true, true, true, null, null, 15);
        var controller = CreateController(service);

        var response = await controller.GetMovies(paging, "Drama", 2024, "Alex Rivera", "Example", personId: 15);

        var result = Assert.IsType<PagedResult<MovieLookupResponse>>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal((4, 2, 3, 2), (result.TotalItems, result.CurrentPage, result.PageSize, result.TotalPages));
        Assert.Equal(item.Id, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task GetMovieSkipsCastByDefault()
    {
        var summary = new MovieDTO { Id = 7, Title = "Example" };
        var service = ControllerTestServices.Returns<IMovieService, MovieDTO?>(
            nameof(IMovieService.GetMovieByIdAsync), summary, 7, false, true, true);
        var controller = CreateController(service);

        var response = await controller.GetMovie(7);

        var lookup = Assert.IsType<MovieLookupResponse>(Assert.IsType<OkObjectResult>(response).Value);
        Assert.Equal(summary.Id, lookup.Id);
        Assert.Null(lookup.Actors);
        Assert.Same(summary.Reviews, lookup.Reviews);
    }

    [Fact]
    public async Task GetMovieIncludesCastWhenRequested()
    {
        var withCast = new MovieDTO { Id = 7, Title = "Example" };
        var service = ControllerTestServices.Returns<IMovieService, MovieDTO?>(
            nameof(IMovieService.GetMovieByIdAsync), withCast, 7, true, true, true);
        var controller = CreateController(service);

        var response = await controller.GetMovie(7, withActors: true);

        var lookup = Assert.IsType<MovieLookupResponse>(Assert.IsType<OkObjectResult>(response).Value);
        Assert.Same(withCast.Actors, lookup.Actors);
    }

    [Fact]
    public async Task GetMovieOmitsReviewsWhenDisabled()
    {
        var movie = new MovieDTO { Id = 7 };
        var service = ControllerTestServices.Returns<IMovieService, MovieDTO?>(
            nameof(IMovieService.GetMovieByIdAsync), movie, 7, false, false, true);
        var controller = CreateController(service);

        var response = await controller.GetMovie(7, withReviews: false);

        var lookup = Assert.IsType<MovieLookupResponse>(Assert.IsType<OkObjectResult>(response).Value);
        Assert.Null(lookup.Reviews);
    }

    [Fact]
    public async Task GetMovieDetailsReturnsNotFoundForMissingMovie()
    {
        var service = ControllerTestServices.Returns<IMovieService, MovieDTO?>(
            nameof(IMovieService.GetMovieByIdAsync), null, 7, true, true, true);
        var controller = CreateController(service);

        var response = await controller.GetMovieDetails(7);

        Assert.IsType<NotFoundResult>(response.Result);
    }

    [Fact]
    public async Task CreateMovieReturnsSavedMovieAndLookupRoute()
    {
        var request = new MovieCreateDTO { Title = "Example", Year = 2024, GenreId = 2, Duration = 6000 };
        var saved = new MovieDTO { Id = 17, Title = request.Title };
        var service = ControllerTestServices.Returns<IMovieService, ServiceResult<MovieDTO>>(
            nameof(IMovieService.CreateMovieAsync), ServiceResult<MovieDTO>.Success(saved), request);
        var controller = CreateController(service);

        var response = await controller.CreateMovie(request);

        var created = Assert.IsType<CreatedAtActionResult>(response.Result);
        Assert.Equal(nameof(MoviesV2Controller.GetMovie), created.ActionName);
        Assert.Equal(saved.Id, created.RouteValues!["id"]);
        Assert.Same(saved, created.Value);
    }

    [Fact]
    public async Task UpdateMovieReturnsNoContentOnSuccess()
    {
        var request = new MovieUpdateDTO { Title = "Example", Year = 2024, GenreId = 2, Duration = 6000 };
        var saved = new MovieDTO { Id = 7, Title = request.Title };
        var service = ControllerTestServices.Returns<IMovieService, ServiceResult<MovieDTO>>(
            nameof(IMovieService.UpdateMovieAsync), ServiceResult<MovieDTO>.Success(saved), 7, request);
        var controller = CreateController(service);

        var response = await controller.UpdateMovie(7, request);

        Assert.IsType<NoContentResult>(response);
    }

    [Fact]
    public async Task EmptyPatchReturnsConfirmationAndMovie()
    {
        var patch = new JsonPatchDocument<MovieDTO>();
        var saved = new MovieDTO { Id = 7, Title = "Example" };
        var service = ControllerTestServices.Returns<IMovieService, ServiceResult<MovieDTO>>(
            nameof(IMovieService.PatchMovieAsync), ServiceResult<MovieDTO>.Success(saved), 7, new MoviePatch());
        var controller = CreateController(service);

        var response = await controller.PatchMovie(7, patch);

        var ok = Assert.IsType<OkObjectResult>(response);
        var body = JsonSerializer.SerializeToElement(ok.Value, JsonSerializerOptions.Web);
        Assert.Equal("No changes requested.", body.GetProperty("message").GetString());
        Assert.Equal(0, body.GetProperty("patchedFields").GetArrayLength());
        Assert.Equal(saved.Id, body.GetProperty("movie").GetProperty("id").GetInt32());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteMovieReflectsServiceOutcome(bool deleted)
    {
        var result = deleted ? ServiceResult<bool>.Success(true) : ServiceResult<bool>.NotFound("Missing");
        var service = ControllerTestServices.Returns<IMovieService, ServiceResult<bool>>(
            nameof(IMovieService.DeleteMovieAsync), result, 7);
        var controller = CreateController(service);

        var response = await controller.DeleteMovie(7);

        if (deleted) Assert.IsType<NoContentResult>(response);
        else Assert.IsType<NotFoundResult>(response);
    }
}
