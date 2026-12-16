using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;

namespace MovieAPI.Contracts.Services;

public interface IPersonService
{
    Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging);
    Task<PersonDTO?> GetPersonByIdAsync(int id);
    Task<ServiceResult<PersonDTO>> UpdatePersonAsync(int id, PersonUpdateDTO request);
}
