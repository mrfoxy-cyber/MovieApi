using System.Linq.Expressions;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Data.Extensions;
using Microsoft.EntityFrameworkCore;

namespace MovieAPI.Data.Repositories;

public class PersonRepository(MovieContext context) : IPersonRepository
{
    private static readonly Expression<Func<Person, PersonDTO>> Projection = person => new PersonDTO
    {
        Id = person.Id,
        Name = person.Name,
        LastName = person.LastName,
        BirthDate = person.BirthDate == default ? null : person.BirthDate
    };
    private static readonly Func<Person, PersonDTO> ToDto = Projection.Compile();

    public Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging) =>
        context.Set<Person>().AsNoTracking().Select(Projection)
            .OrderBy(person => person.Id).ToPagedResultAsync(paging);

    public Task<PersonDTO?> GetPersonAsync(int personId) =>
        context.Set<Person>().AsNoTracking().Where(person => person.Id == personId)
            .Select(Projection).SingleOrDefaultAsync();

    public async Task<PersonDTO?> StageUpdateAsync(int personId, PersonUpdateDTO request)
    {
        var person = await context.Set<Person>().FindAsync(personId);
        if (person is null) return null;

        // Update the existing shared person, retaining all actor and reviewer relationships.
        person.Name = request.Name;
        person.LastName = request.LastName;
        person.BirthDate = request.BirthDate ?? default;
        return ToDto(person);
    }
}
