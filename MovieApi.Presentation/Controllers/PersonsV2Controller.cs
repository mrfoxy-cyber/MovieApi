using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Lists and updates personal details for people in the movie catalog.</summary>
[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/persons")]
public class PersonsV2Controller(IServiceManager services) : ControllerBase
{
    /// <summary>Lists people in the catalog.</summary>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of people ordered by person ID.</returns>
    [HttpGet]
    public async Task<ActionResult<PagedResult<PersonDTO>>> GetPersons([FromQuery] PagingParameters paging)
    {
        return Ok(await services.Persons.GetAllPersonsAsync(paging));
    }

    /// <summary>Gets a person by ID.</summary>
    /// <param name="id">The person ID.</param>
    /// <returns>The person’s name and birth date, if known.</returns>
    /// <response code="404">No person has this ID.</response>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<PersonDTO>> GetPersonById(int id)
    {
        var person = await services.Persons.GetPersonByIdAsync(id);
        if (person is null) return NotFound();
        return Ok(person);
    }

    /// <summary>Updates a person’s name and birth date.</summary>
    /// <param name="id">The person ID.</param>
    /// <param name="request">The replacement first name, last name and optional birth date.</param>
    /// <returns>The updated person.</returns>
    /// <response code="400">The personal details are invalid.</response>
    /// <response code="404">No person has this ID.</response>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<PersonDTO>> UpdatePerson(int id, PersonDTO request)
    {
        var person = await services.Persons.UpdatePersonAsync(id, request);
        if (person is null) return NotFound();
        return Ok(person);
    }
}
