using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.DomainContracts;

namespace MovieAPI.Services;

public class PersonService(IUnitOfwork unitOfWork) : IPersonService
{
    public async Task<IEnumerable<PersonDTO>> GetAllPersonsAsync()
    {
        var persons = await unitOfWork.Persons.GetAllPersonsAsync();
        return persons.Select(DtoMapper.ToPersonDTO).ToList();
    }

    public async Task<PersonDTO?> GetPersonByIdAsync(int id)
    {
        var person = await unitOfWork.Persons.GetPersonAsync(id);
        return person is null ? null : DtoMapper.ToPersonDTO(person);
    }

    public async Task<PersonDTO?> UpdatePersonAsync(int id, PersonUpdateDTO request)
    {
        var person = await unitOfWork.Persons.GetPersonAsync(id);
        if (person is null) return null;

        UpdatePersonInMemory(person, request);
        await unitOfWork.SaveChangesAsync();
        return DtoMapper.ToPersonDTO(person);
    }

    public void UpdatePersonInMemory(Person person, PersonUpdateDTO request)
    {
        person.Name = request.Name;
        person.LastName = request.LastName;
        person.BirthDate = request.BirthDate ?? default;
    }
}
