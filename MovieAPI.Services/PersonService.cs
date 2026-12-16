using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Services;

internal sealed class PersonService(IUnitOfwork unitOfWork) : IPersonService
{
    public Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging) =>
        unitOfWork.Persons.GetAllPersonsAsync(paging);

    public Task<PersonDTO?> GetPersonByIdAsync(int id) => unitOfWork.Persons.GetPersonAsync(id);

    [UnitOfWork]
    public Task<PersonDTO?> UpdatePersonAsync(int id, PersonUpdateDTO request) =>
        unitOfWork.Persons.StageUpdateAsync(id, request);
}
