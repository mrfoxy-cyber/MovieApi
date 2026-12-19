using Microsoft.AspNetCore.Mvc;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.ApiContracts.Pagination;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Presentation.Responses;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Contracts.ServiceResults;
using System.Text.Json;
using Xunit;

namespace MovieAPI.Tests.Controllers;

[Trait("Priority", "Normal")]
public class MoviesV2ControllerTests
{
    private static MoviesV2Controller CreateController(IMovieService service) =>
        new(new ControllerTestServices { Movies = service });

    [Fact]
    public async Task GetMoviesReturnsRequestedPage()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 3 };
        var item = new MovieDTO { Id = 7, Title = "Example" };
        var page = new PagedResult<MovieDTO>([item], 4, 2, 3);
        var service = ControllerTestServices.Returns<IMovieService, PagedResult<MovieDTO>>(
            nameof(IMovieService.GetMoviesAsync), page, "Drama", 2024, "Alex Rivera", "Example", paging,
            true, true, true, null, null, 15, "amp");
        var controller = CreateController(service);

        var response = await controller.GetMovies(paging, "Drama", 2024, "Alex Rivera", "Example", personId: 15, search: "amp");

        var result = Assert.IsType<PagedResponse<MovieLookupResponse>>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal((4, 2, 3, 2), (result.TotalItems, result.CurrentPage, result.PageSize, result.TotalPages));
        Assert.Equal(item.Id, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task SummaryPageCopiesMoviesInOrderAndKeepsPagingInformation()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 2 };
        var first = new MovieDTO { Id = 7, Title = "Example", Year = 2024, Duration = 6000,
            Country = "Sweden", GenreId = 1, Genre = "Drama", PosterPath = "posters/example.png" };
        var second = new MovieDTO { Id = 9, Title = "Another", Year = 2025, Duration = 5400 };
        var page = new PagedResult<MovieDTO>([first, second], 5, 2, 2);
        var service = ControllerTestServices.Returns<IMovieService, PagedResult<MovieDTO>>(
            nameof(IMovieService.GetMoviesAsync), page, null, null, null, null, paging,
            false, false, false, null, null, null, null);
        var controller = CreateController(service);

        var response = await controller.GetMovies(paging, withActors: false, withReviews: false, withDetails: false);
        var result = Assert.IsType<PagedResponse<MovieLookupResponse>>(Assert.IsType<OkObjectResult>(response.Result).Value);

        first.Title = "Changed after mapping";
        Assert.Equal((5, 2, 2, 3), (result.TotalItems, result.CurrentPage, result.PageSize, result.TotalPages));
        var json = JsonSerializer.SerializeToElement(result, JsonSerializerOptions.Web);
        var summaries = json.Deserialize<PagedResponse<MovieSummaryResponse>>(JsonSerializerOptions.Web)!;
        Assert.Collection(summaries.Items,
            item => Assert.Equal(new MovieSummaryResponse(7, "Example", 2024, 6000, "Sweden", 1, "Drama", "posters/example.png"), item),
            item => Assert.Equal(new MovieSummaryResponse(9, "Another", 2025, 5400, null, null, null), item));
    }

    [Fact]
    public async Task GetMovieSkipsCastByDefault()
    {
        var summary = new MovieDTO { Id = 7, Title = "Example",
            Reviews = [new ReviewDTO { Id = 1, ReviewerName = "Sam", Comment = "Great", Rating = 5 }] };
        var service = ControllerTestServices.Returns<IMovieService, MovieDTO?>(
            nameof(IMovieService.GetMovieByIdAsync), summary, 7, false, true, true);
        var controller = CreateController(service);

        var response = await controller.GetMovie(7);

        var lookup = Assert.IsType<MovieLookupResponse>(Assert.IsType<OkObjectResult>(response).Value);
        Assert.Equal(summary.Id, lookup.Id);
        Assert.Null(lookup.Actors);
        summary.Reviews.Clear();
        Assert.Equal(new MovieReviewResponse(1, "Sam", "Great", 5), Assert.Single(lookup.Reviews!));
    }

    [Fact]
    public async Task GetMovieIncludesCastWhenRequested()
    {
        var withCast = new MovieDTO { Id = 7, Title = "Example",
            Actors = [new ActorDTO { Id = 3, Name = "Alex", LastName = "Rivera" }] };
        var service = ControllerTestServices.Returns<IMovieService, MovieDTO?>(
            nameof(IMovieService.GetMovieByIdAsync), withCast, 7, true, true, true);
        var controller = CreateController(service);

        var response = await controller.GetMovie(7, withActors: true);

        var lookup = Assert.IsType<MovieLookupResponse>(Assert.IsType<OkObjectResult>(response).Value);
        withCast.Actors.Clear();
        Assert.Equal(new MovieActorResponse(3, null, "Alex", "Rivera", null), Assert.Single(lookup.Actors!));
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
