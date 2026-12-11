using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Services;

public class PersonService(IUnitOfwork unitOfWork) : IPersonService
{
    public async Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging)
    {
        var personPage = await unitOfWork.Persons.GetAllPersonsAsync(paging);
        var items = personPage.Items.Select(DtoMapper.ToPersonDTO).ToList();
        return new PagedResult<PersonDTO>(
            items, personPage.TotalItems, personPage.CurrentPage, personPage.PageSize);
    }

    public async Task<PersonDTO?> GetPersonByIdAsync(int id)
    {
        var person = await unitOfWork.Persons.GetPersonAsync(id);
        return person is null ? null : DtoMapper.ToPersonDTO(person);
    }

    public Task<PersonDTO?> UpdatePersonAsync(int id, PersonUpdateDTO request)
        => unitOfWork.ExecuteInTransactionAsync<PersonDTO?>(async () =>
        {
            var person = await unitOfWork.Persons.GetPersonAsync(id);
            if (person is null) return null;

            UpdatePersonInMemory(person, request);
            await unitOfWork.SaveChangesAsync();
            return DtoMapper.ToPersonDTO(person);
        });

    public void UpdatePersonInMemory(Person person, PersonUpdateDTO request)
    {
        person.Name = request.Name;
        person.LastName = request.LastName;
        person.BirthDate = request.BirthDate ?? default;
    }
}
