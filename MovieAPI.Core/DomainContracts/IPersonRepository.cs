using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts;

public interface IPersonRepository
{
    Task<PagedResult<Person>> GetAllPersonsAsync(PagingParameters paging);
    Task<Person?> GetPersonAsync(int personId);
}
