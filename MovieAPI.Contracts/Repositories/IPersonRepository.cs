using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Contracts.Repositories;

public interface IPersonRepository
{
    Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging);
    Task<PersonDTO?> GetPersonAsync(int personId);
    Task<PersonDTO?> StageUpdateAsync(int personId, PersonWrite request);
}
