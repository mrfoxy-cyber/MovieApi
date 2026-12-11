using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Presentation.Controllers;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Core.ServiceResults;
using System.Text.Json;
using Xunit;

namespace MovieAPI.Tests.Controllers;

public class MoviesV2ControllerTests
{
    [Fact]
    public async Task GetMoviesReturnsRequestedPage()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 3 };
        var item = new MovieDTO { Id = 7, Title = "Example" };
        var page = new PagedResult<MovieDTO>([item], 4, 2, 3);
        var service = ControllerTestServices.Returns<IMovieService, PagedResult<MovieDTO>>(
            nameof(IMovieService.GetMoviesAsync), page, "Drama", 2024, "Alex Rivera", "Example", paging);
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = service });

        var response = await controller.GetMovies(paging, "Drama", 2024, "Alex Rivera", "Example");

        Assert.Same(page, Assert.IsType<OkObjectResult>(response.Result).Value);
    }

    [Fact]
    public async Task GetMovieReturnsSummaryByDefault()
    {
        var summary = new MovieDTO { Id = 7, Title = "Example" };
        var service = ControllerTestServices.Returns<IMovieService, MovieDTO?>(
            nameof(IMovieService.GetMovieByIdAsync), summary, 7);
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = service });

        var response = await controller.GetMovie(7);

        Assert.Same(summary, Assert.IsType<OkObjectResult>(response).Value);
    }

    [Fact]
    public async Task GetMovieIncludesCastWhenRequested()
    {
        var summary = new MovieDTO { Id = 7, Title = "Example" };
        var withCast = new MovieWithActorsDTO { Movie = summary, Actors = [] };
        var service = ControllerTestServices.Returns<IMovieService, MovieWithActorsDTO?>(
            nameof(IMovieService.GetMovieWithActorsAsync), withCast, 7);
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = service });

        var response = await controller.GetMovie(7, withActors: true);

        Assert.Same(withCast, Assert.IsType<OkObjectResult>(response).Value);
    }

    [Fact]
    public async Task GetMovieDetailsReturnsNotFoundForMissingMovie()
    {
        var service = ControllerTestServices.Returns<IMovieService, MovieDetailDTO?>(
            nameof(IMovieService.GetMovieDetailsAsync), null, 7);
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = service });

        var response = await controller.GetMovieDetails(7);

        Assert.IsType<NotFoundResult>(response.Result);
    }

    [Fact]
    public async Task CreateMovieReturnsSavedMovieAndLookupRoute()
    {
        var request = new MovieCreateV2DTO { Title = "Example", Year = 2024, GenreId = 2, Duration = 6000 };
        var saved = new MovieDTO { Id = 17, Title = request.Title };
        var service = ControllerTestServices.Returns<IMovieService, ServiceResult<MovieDTO>>(
            nameof(IMovieService.CreateMovieAsync), ServiceResult<MovieDTO>.Success(saved), request);
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = service });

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
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = service });

        var response = await controller.UpdateMovie(7, request);

        Assert.IsType<NoContentResult>(response);
    }

    [Fact]
    public async Task EmptyPatchReturnsConfirmationAndMovie()
    {
        var patch = new JsonPatchDocument<MoviePatchDTO>();
        var saved = new MovieDTO { Id = 7, Title = "Example" };
        var service = ControllerTestServices.Returns<IMovieService, ServiceResult<MovieDTO>>(
            nameof(IMovieService.PatchMovieAsync), ServiceResult<MovieDTO>.Success(saved), 7, patch);
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = service });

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
        var service = ControllerTestServices.Returns<IMovieService, bool>(
            nameof(IMovieService.DeleteMovieAsync), deleted, 7);
        var controller = new MoviesV2Controller(new ControllerTestServices { Movies = service });

        var response = await controller.DeleteMovie(7);

        if (deleted) Assert.IsType<NoContentResult>(response);
        else Assert.IsType<NotFoundResult>(response);
    }
}
