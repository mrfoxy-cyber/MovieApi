using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Contracts.Services;

public interface IPersonService
{
    Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging);
    Task<PersonDTO?> GetPersonByIdAsync(int id);
    Task<PersonDTO?> UpdatePersonAsync(int id, PersonUpdateDTO request);
}
