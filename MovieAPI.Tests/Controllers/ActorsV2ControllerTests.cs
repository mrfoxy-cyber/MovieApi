using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Contracts.ServiceResults;
using Xunit;

namespace MovieAPI.Tests.Controllers;

[Trait("Priority", "Normal")]
public class ActorsV2ControllerTests
{
    [Fact]
    public async Task GetActorsReturnsRequestedPage()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 3 };
        var item = new ActorDTO { Id = 3, Name = "Alex", LastName = "Rivera" };
        var page = new PagedResult<ActorDTO>([item], 4, 2, 3);
        var service = ControllerTestServices.Returns<IActorService, PagedResult<ActorDTO>>(
            nameof(IActorService.GetAllActorsAsync), page, paging);
        var controller = new ActorsV2Controller(new ControllerTestServices { Actors = service });

        var response = await controller.GetActors(paging);

        Assert.Same(page, Assert.IsType<OkObjectResult>(response.Result).Value);
    }

    [Fact]
    public async Task GetActorByIdReturnsNotFoundForMissingActor()
    {
        var service = ControllerTestServices.Returns<IActorService, ActorDTO?>(
            nameof(IActorService.GetActorByIdAsync), null, 3);
        var controller = new ActorsV2Controller(new ControllerTestServices { Actors = service });

        var response = await controller.GetActorById(3);

        Assert.IsType<NotFoundResult>(response.Result);
    }

    [Fact]
    public async Task CreateActorReturnsSavedActorAndLookupRoute()
    {
        var request = new ActorCreateDTO { Name = "Alex", LastName = "Rivera" };
        var saved = new ActorDTO { Id = 3, Name = request.Name, LastName = request.LastName };
        var service = ControllerTestServices.Returns<IActorService, ServiceResult<ActorDTO>>(
            nameof(IActorService.CreateActorAsync), ServiceResult<ActorDTO>.Success(saved), request);
        var controller = new ActorsV2Controller(new ControllerTestServices { Actors = service });

        var response = await controller.CreateActor(request);

        var created = Assert.IsType<CreatedAtActionResult>(response.Result);
        Assert.Equal(nameof(ActorsV2Controller.GetActorById), created.ActionName);
        Assert.Equal(saved.Id, created.RouteValues!["id"]);
        Assert.Same(saved, created.Value);
    }

    [Fact]
    public async Task PutActorReturnsNotFoundForMissingActor()
    {
        var request = new ActorUpdateDTO { Name = "Alex", LastName = "Rivera" };
        var service = ControllerTestServices.Returns<IActorService, ServiceResult<ActorDTO>>(
            nameof(IActorService.UpdateActorAsync), ServiceResult<ActorDTO>.NotFound("Missing"), 3, request);
        var controller = new ActorsV2Controller(new ControllerTestServices { Actors = service });

        var response = await controller.PutActor(3, request);

        Assert.IsType<NotFoundResult>(response);
    }

    [Fact]
    [Trait("TestType", "Controller unit")]
    [Trait("BusinessRule", "BR-009")]
    [Trait("TestCase", "BR-009-T02")]
    public async Task DeleteActorAssignedToMovieReturnsConflict()
    {
        var service = ControllerTestServices.Returns<IActorService, ServiceResult<bool>>(
            nameof(IActorService.DeleteActorAsync), ServiceResult<bool>.Failure(ServiceError.Conflict,
                MovieAPI.Core.Errors.ErrorMessages.ActorHasMovies(3)), 3);
        var controller = new ActorsV2Controller(new ControllerTestServices { Actors = service });

        var response = await controller.DeleteActor(3);

        var error = Assert.IsType<ObjectResult>(response);
        Assert.Equal(409, error.StatusCode);
        Assert.Contains("Actor 3", Assert.IsType<ProblemDetails>(error.Value).Detail);
    }

    [Fact]
    public async Task AddActorToMovieForwardsBothIdsAndReturnsNoContent()
    {
        var service = ControllerTestServices.Returns<IActorService, ServiceResult<bool>>(
            nameof(IActorService.AddActorToMovieAsync), ServiceResult<bool>.Success(true), 7, 3, false);
        var controller = new ActorsV2Controller(new ControllerTestServices { Actors = service });

        var response = await controller.AddActorToMovie(7, 3);

        Assert.IsType<NoContentResult>(response);
    }
}
