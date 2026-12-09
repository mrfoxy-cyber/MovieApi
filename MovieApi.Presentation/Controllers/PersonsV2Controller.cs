using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;

namespace MovieAPI.Presentation.Controllers;

[ApiController]
[Route("api/v2/persons")]
public class PersonsV2Controller(IServiceManager services) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<PersonDTO>>> GetPersons()
    {
        return Ok(await services.Persons.GetAllPersonsAsync());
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
