using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.Services;

public interface IPersonService
{
    // Updates the supplied Person in memory. The calling operation saves the changes.
    void UpdatePersonInMemory(Person person, PersonUpdateDTO request);
}
