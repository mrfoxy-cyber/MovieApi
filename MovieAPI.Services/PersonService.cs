using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Pagination;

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
    /// <returns>The proposed personal details, or null for a missing person. The interceptor skips the save in that case.</returns>
    [UnitOfWork]
    public Task<PersonDTO?> UpdatePersonAsync(int id, PersonUpdateDTO request) =>
        unitOfWork.Persons.StageUpdateAsync(id, new PersonWrite(request.Name, request.LastName, request.BirthDate));
}
