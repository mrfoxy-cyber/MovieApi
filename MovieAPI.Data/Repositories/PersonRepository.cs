using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Data.Extensions;
using Microsoft.EntityFrameworkCore;

namespace MovieAPI.Data.Repositories;

public class PersonRepository(MovieContext context) : IPersonRepository
{
    public Task<PagedResult<Person>> GetAllPersonsAsync(PagingParameters paging)
    {
        return context.Set<Person>()
            .AsNoTracking()
            .OrderBy(person => person.Id)
            .ToPagedResultAsync(paging);
    }

    public async Task<Person?> GetPersonAsync(int personId)
    {
        return await context.Set<Person>().FindAsync(personId);
    }
}
