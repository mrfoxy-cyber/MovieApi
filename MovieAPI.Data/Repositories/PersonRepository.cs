using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace MovieAPI.Data.Repositories;

public class PersonRepository(MovieContext context) : IPersonRepository
{
    public async Task<IEnumerable<Person>> GetAllPersonsAsync()
    {
        return await context.Set<Person>().AsNoTracking().ToListAsync();
    }

    public async Task<Person?> GetPersonAsync(int personId)
    {
        return await context.Set<Person>().FindAsync(personId);
    }
}
