using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

[ApiController]
[Route("api/v2/persons")]
public class PersonsV2Controller(IServiceManager services) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<PersonDTO>>> GetPersons([FromQuery] PagingParameters paging)
    {
        return Ok(await services.Persons.GetAllPersonsAsync(paging));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PersonDTO>> GetPersonById(int id)
    {
        var person = await services.Persons.GetPersonByIdAsync(id);
        if (person is null) return NotFound();
        return Ok(person);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<PersonDTO>> UpdatePerson(int id, PersonUpdateDTO request)
    {
        var person = await services.Persons.UpdatePersonAsync(id, request);
        if (person is null) return NotFound();
        return Ok(person);
    }
}
