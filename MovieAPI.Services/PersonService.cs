using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;

namespace MovieAPI.Services;

public class PersonService : IPersonService
{
    public void UpdatePersonInMemory(Person person, PersonUpdateDTO request)
    {
        person.Name = request.Name;
        person.LastName = request.LastName;
        person.BirthDate = request.BirthDate ?? default;
    }
}
