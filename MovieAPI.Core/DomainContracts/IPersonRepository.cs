using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts;

public interface IPersonRepository
{
    Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging);
    Task<PersonDTO?> GetPersonAsync(int personId);
    Task<PersonDTO?> StageUpdateAsync(int personId, PersonUpdateDTO request);
}
