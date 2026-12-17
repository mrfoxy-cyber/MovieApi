using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Presentation.Controllers;
using Xunit;

namespace MovieAPI.Tests.Controllers;

[Trait("Priority", "Normal")]
public class PersonsV2ControllerTests
{
    private static PersonsV2Controller CreateController(IPersonService service) =>
        new(new ControllerTestServices { Persons = service }, NullLogger<PersonsV2Controller>.Instance);

    [Fact]
    public async Task GetPersonsReturnsRequestedPage()
    {
        var paging = new PagingParameters { Page = 2, PageSize = 3 };
        var item = new PersonDTO { Id = 3, Name = "Alex", LastName = "Rivera" };
        var page = new PagedResult<PersonDTO>([item], 4, 2, 3);
        var service = ControllerTestServices.Returns<IPersonService, PagedResult<PersonDTO>>(
            nameof(IPersonService.GetAllPersonsAsync), page, paging);
        var controller = CreateController(service);

        var response = await controller.GetPersons(paging);

        Assert.Same(page, Assert.IsType<OkObjectResult>(response.Result).Value);
    }

    [Fact]
    public async Task GetPersonByIdReturnsNotFoundForMissingPerson()
    {
        var service = ControllerTestServices.Returns<IPersonService, PersonDTO?>(
            nameof(IPersonService.GetPersonByIdAsync), null, 3);
        var controller = CreateController(service);

        var response = await controller.GetPersonById(3);

        Assert.IsType<NotFoundResult>(response.Result);
    }

    [Fact]
    public async Task UpdatePersonReturnsUpdatedPerson()
    {
        var request = new PersonUpdateDTO { Name = "Alex", LastName = "Rivera" };
        var saved = new PersonDTO { Id = 3, Name = request.Name, LastName = request.LastName };
        var service = ControllerTestServices.Returns<IPersonService, ServiceResult<PersonDTO>>(
            nameof(IPersonService.UpdatePersonAsync), ServiceResult<PersonDTO>.Success(saved), 3, request);
        var controller = CreateController(service);

        var response = await controller.UpdatePerson(3, request);

        Assert.Same(saved, Assert.IsType<OkObjectResult>(response.Result).Value);
    }
}
