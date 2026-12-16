using System.Linq.Expressions;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Data.Extensions;
using Microsoft.EntityFrameworkCore;

namespace MovieAPI.Data.Repositories;

/// <summary>Updates the shared person record while preserving actor and reviewer relationships.</summary>
/// <remarks>
/// A person may have several stage names and may also write reviews. Reading from the person table
/// returns one row per person even when several actor IDs point to it. Editing that row in place
/// lets a single correction reach every cast and reviewer projection that reads the person's name.
/// </remarks>
public class PersonRepository(MovieContext context) : IPersonRepository
{
    /// <summary>Translate the stored default birth date to null for both SQL projections and in-memory update results.</summary>
    /// <remarks>This convention keeps an unknown date out of the API, at the cost of reserving the default date for that purpose.</remarks>
    private static readonly Expression<Func<Person, PersonDTO>> Projection = person => new PersonDTO
    {
        Id = person.Id,
        Name = person.Name,
        LastName = person.LastName,
        BirthDate = person.BirthDate == default ? null : person.BirthDate
    };
    private static readonly Func<Person, PersonDTO> ToDto = Projection.Compile();

    /// <summary>Page by person ID so two people sharing the same name remain distinct and consistently ordered.</summary>
    public Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging) =>
        context.Set<Person>().AsNoTracking().Select(Projection)
            .OrderBy(person => person.Id).ToPagedResultAsync(paging);

    /// <summary>Project a single identity without tracking it. Checking a reviewer needs no actor or review collection.</summary>
    public Task<PersonDTO?> GetPersonAsync(int personId) =>
        context.Set<Person>().AsNoTracking().Where(person => person.Id == personId)
            .Select(Projection).SingleOrDefaultAsync();

    /// <summary>Find the tracked person by key and change only personal fields. A missing key returns null so the service can skip the save.</summary>
    public async Task<PersonDTO?> StageUpdateAsync(int personId, PersonWrite request)
    {
        var person = await context.Set<Person>().FindAsync(personId);
        if (person is null) return null;

        person.Name = request.Name;
        person.LastName = request.LastName;
        person.BirthDate = request.BirthDate ?? default;
        return ToDto(person);
    }
}
