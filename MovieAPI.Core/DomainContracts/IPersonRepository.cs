using MovieAPI.Core.Models;

namespace MovieAPI.Core.DomainContracts;

public interface IPersonRepository
{
    Task<IEnumerable<Person>> GetAllPersonsAsync();
    Task<Person?> GetPersonAsync(int personId);
}
