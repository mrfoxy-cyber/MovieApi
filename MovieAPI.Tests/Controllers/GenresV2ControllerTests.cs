using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Contracts.ServiceResults;
using Xunit;

namespace MovieAPI.Tests.Controllers;

[Trait("Priority", "Normal")]
public class GenresV2ControllerTests
{
    private static GenresV2Controller CreateController(IGenreService service) =>
        new(new ControllerTestServices { Genres = service }, NullLogger<GenresV2Controller>.Instance);

    [Fact]
    public async Task GetGenresReturnsRequestedPage()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 3 };
        var item = new GenreDTO { Id = 2, Name = "Drama" };
        var page = new PagedResult<GenreDTO>([item], 4, 2, 3);
        var service = ControllerTestServices.Returns<IGenreService, PagedResult<GenreDTO>>(
            nameof(IGenreService.GetAllGenresAsync), page, paging);
        var controller = CreateController(service);

        var response = await controller.GetGenres(paging);

        Assert.Same(page, Assert.IsType<OkObjectResult>(response.Result).Value);
    }

    [Fact]
    public async Task GetGenreByIdReturnsNotFoundForMissingGenre()
    {
        var service = ControllerTestServices.Returns<IGenreService, GenreDTO?>(
            nameof(IGenreService.GetGenreByIdAsync), null, 2);
        var controller = CreateController(service);

        var response = await controller.GetGenreById(2);

        Assert.IsType<NotFoundResult>(response.Result);
    }

    [Fact]
    public async Task CreateGenreReturnsSavedGenreAndLookupRoute()
    {
        var request = new GenreCreateDTO { Name = "Drama" };
        var saved = new GenreDTO { Id = 2, Name = request.Name };
        var service = ControllerTestServices.Returns<IGenreService, ServiceResult<GenreDTO>>(
            nameof(IGenreService.CreateGenreAsync), ServiceResult<GenreDTO>.Success(saved), request);
        var controller = CreateController(service);

        var response = await controller.CreateGenre(request);

        var created = Assert.IsType<CreatedAtActionResult>(response.Result);
        Assert.Equal(nameof(GenresV2Controller.GetGenreById), created.ActionName);
        Assert.Equal(saved.Id, created.RouteValues!["id"]);
        Assert.Same(saved, created.Value);
    }

    [Fact]
    public async Task UpdateGenreReturnsNoContentOnSuccess()
    {
        var request = new GenreUpdateDTO { Name = "Drama" };
        var saved = new GenreDTO { Id = 2, Name = request.Name };
        var service = ControllerTestServices.Returns<IGenreService, ServiceResult<GenreDTO>>(
            nameof(IGenreService.UpdateGenreAsync), ServiceResult<GenreDTO>.Success(saved), 2, request);
        var controller = CreateController(service);

        var response = await controller.UpdateGenre(2, request);

        Assert.IsType<NoContentResult>(response);
    }

    [Fact]
    public async Task DeleteGenreReturnsNoContentOnSuccess()
    {
        var service = ControllerTestServices.Returns<IGenreService, ServiceResult<bool>>(
            nameof(IGenreService.DeleteGenreAsync), ServiceResult<bool>.Success(true), 2);
        var controller = CreateController(service);

        var response = await controller.DeleteGenre(2);

        Assert.IsType<NoContentResult>(response);
    }
}
