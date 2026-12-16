using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

/// <summary>Reads and updates the person shared by actor identities and reviews.</summary>
/// <remarks>
/// Personal details have one owner. A spelling correction can therefore reach both an actor's cast
/// entry and a review by the same person. The service exposes lookup and correction without giving
/// this route control over stage names, cast assignments or review content.
/// </remarks>
internal sealed class PersonService(IUnitOfwork unitOfWork) : IPersonService
{
    public Task<PagedResult<PersonDTO>> GetAllPersonsAsync(PagingParameters paging) =>
        unitOfWork.Persons.GetAllPersonsAsync(paging);

    /// <summary>Look up the shared person by person ID, even when that person has no acting credits.</summary>
    public Task<PersonDTO?> GetPersonByIdAsync(int id) => unitOfWork.Persons.GetPersonAsync(id);

    /// <summary>Let one tracked lookup establish existence and stage the correction. A separate existence query would repeat the lookup.</summary>
    /// <returns>The proposed personal details or a not-found result.</returns>
    [UnitOfWork]
    public async Task<ServiceResult<PersonDTO>> UpdatePersonAsync(int id, PersonUpdateDTO request)
    {
        var person = await unitOfWork.Persons.StageUpdateAsync(id,
            new PersonWrite(request.Name, request.LastName, request.BirthDate));
        return person is null ? ServiceResult<PersonDTO>.NotFound(ErrorMessages.PersonNotFound)
            : ServiceResult<PersonDTO>.Success(person);
    }
}
