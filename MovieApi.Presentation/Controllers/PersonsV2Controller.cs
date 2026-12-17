using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Only GET and PUT are available. Updating a person changes the name shown on linked actors and reviews.</summary>
[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/persons")]
public class PersonsV2Controller(IServiceManager services, ILogger<PersonsV2Controller> logger) : ServiceControllerBase
{
    /// <summary>Lists people in the catalog.</summary>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of people ordered by person ID.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    [HttpGet]
    [ProducesResponseType<PagedResult<PersonDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<PersonDTO>>> GetPersons([FromQuery] PagingParameters paging)
    {
        logger.LogDebug("Fetching people on page {Page} with page size {PageSize}", paging.Page, paging.PageSize);
        return Ok(await services.Persons.GetAllPersonsAsync(paging));
    }

    /// <summary>Gets a person by ID.</summary>
    /// <param name="id">The person ID.</param>
    /// <response code="200">The person’s name and birth date, if known.</response>
    /// <response code="404">No person has this ID.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType<PersonDTO>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PersonDTO>> GetPersonById(int id)
    {
        var person = await services.Persons.GetPersonByIdAsync(id);
        logger.LogDebug("Lookup for person {PersonId} completed. Found: {Found}", id, person is not null);
        if (person is null) return NotFound();
        return Ok(person);
    }

    /// <summary>Updates a person’s name and birth date.</summary>
    /// <param name="id">The person ID.</param>
    /// <param name="request">The replacement first name, last name and optional birth date.</param>
    /// <response code="200">The updated person.</response>
    /// <response code="400">The personal details are invalid.</response>
    /// <response code="404">No person has this ID.</response>
    /// <response code="415">The request body has an unsupported media type.</response>
    [TypeFilter<WriteTargetFilter>(Order = int.MinValue)]
    [HttpPut("{id:int}")]
    [ProducesResponseType<PersonDTO>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<PersonDTO>> UpdatePerson(int id, PersonUpdateDTO request)
    {
        var result = await services.Persons.UpdatePersonAsync(id, request);
        if (result.IsSuccess) logger.LogInformation("Updated person {PersonId}", id);
        return result.IsSuccess ? Ok(result.Value) : WriteError(result);
    }
}
