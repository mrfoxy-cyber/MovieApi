using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

/// <summary>Validates genre names and reports missing records before a rename or deletion completes.</summary>
/// <remarks>
/// A genre name influences which rules apply to its movies. The service can reject a blank name
/// immediately. The unit of work checks changes that need the full catalog, such as a rename to
/// Documentary that would put an existing film over the cast or budget limit.
/// </remarks>
internal sealed class GenreService(IUnitOfwork unitOfWork) : IGenreService
{
    public Task<PagedResult<GenreDTO>> GetAllGenresAsync(PagingParameters pagingParameters) =>
        unitOfWork.Genres.GetAllGenresAsync(pagingParameters);

    public Task<GenreDTO?> GetGenreByIdAsync(int id) => unitOfWork.Genres.GetGenreAsync(id);

    /// <summary>Reject an empty name before staging a row and wait for the generated ID before returning the new genre.</summary>
    [UnitOfWork]
    public Task<ServiceResult<GenreDTO>> CreateGenreAsync(GenreCreateDTO request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Task.FromResult(ServiceResult<GenreDTO>.Failure(ServiceError.Validation,
                ErrorMessages.GenreNameRequired, nameof(request.Name)));

        var createResult = unitOfWork.Genres.StageInsert(request.Name);
        return Task.FromResult(ServiceResult<GenreDTO>.SuccessAfterSave(createResult));
    }

    /// <summary>Check existence before validating a rename so a missing target gets a consistent service result.</summary>
    /// <remarks>The initial lookup costs a read. The repository then loads the tracked row only for an accepted name.</remarks>
    [UnitOfWork]
    public async Task<ServiceResult<GenreDTO>> UpdateGenreAsync(int id, GenreUpdateDTO request)
    {
        if (await unitOfWork.Genres.GetGenreAsync(id) is null)
            return ServiceResult<GenreDTO>.Failure(ServiceError.NotFound, ErrorMessages.GenreNotFound);

        if (string.IsNullOrWhiteSpace(request.Name))
            return ServiceResult<GenreDTO>.Failure(ServiceError.Validation,
                ErrorMessages.GenreNameRequired, nameof(request.Name));

        var updated = await unitOfWork.Genres.StageUpdateAsync(id, request.Name);
        return updated is null
            ? ServiceResult<GenreDTO>.Failure(ServiceError.NotFound, ErrorMessages.GenreNotFound)
            : ServiceResult<GenreDTO>.Success(updated);
    }

    /// <summary>Distinguish a missing genre from one that still has movies.</summary>
    /// <remarks>The repository reports absence immediately. A reference found during the save becomes a conflict and rolls back the deletion.</remarks>
    [UnitOfWork]
    public async Task<ServiceResult<bool>> DeleteGenreAsync(int id)
    {
        return await unitOfWork.Genres.StageDeleteAsync(id)
            ? ServiceResult<bool>.Success(true)
            : ServiceResult<bool>.Failure(ServiceError.NotFound, ErrorMessages.GenreNotFound);
    }
}
