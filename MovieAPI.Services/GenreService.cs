using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Services;

internal sealed class GenreService(IUnitOfwork unitOfWork) : IGenreService
{
    public Task<PagedResult<GenreDTO>> GetAllGenresAsync(PagingParameters pagingParameters) =>
        unitOfWork.Genres.GetAllGenresAsync(pagingParameters);

    public Task<GenreDTO?> GetGenreByIdAsync(int id) => unitOfWork.Genres.GetGenreAsync(id);

    [UnitOfWork]
    public Task<ServiceResult<GenreDTO>> CreateGenreAsync(GenreWriteDTO request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Task.FromResult(ServiceResult<GenreDTO>.Failure(ServiceError.Validation,
                "A genre name is required.", nameof(request.Name)));

        var createResult = unitOfWork.Genres.StageInsert(request);
        return Task.FromResult(ServiceResult<GenreDTO>.SuccessAfterSave(createResult));
    }

    [UnitOfWork]
    public async Task<ServiceResult<GenreDTO>> UpdateGenreAsync(int id, GenreWriteDTO request)
    {
        if (await unitOfWork.Genres.GetGenreAsync(id) is null)
            return ServiceResult<GenreDTO>.Failure(ServiceError.NotFound, "The genre does not exist.");

        if (string.IsNullOrWhiteSpace(request.Name))
            return ServiceResult<GenreDTO>.Failure(ServiceError.Validation,
                "A genre name is required.", nameof(request.Name));

        var updated = await unitOfWork.Genres.StageUpdateAsync(id, request);
        return updated is null
            ? ServiceResult<GenreDTO>.Failure(ServiceError.NotFound, "The genre does not exist.")
            : ServiceResult<GenreDTO>.Success(updated);
    }

    [UnitOfWork]
    public async Task<ServiceResult<bool>> DeleteGenreAsync(int id)
    {
        if (await unitOfWork.Genres.GetGenreAsync(id) is null)
            return ServiceResult<bool>.Failure(ServiceError.NotFound, "The genre does not exist.");

        if (await unitOfWork.Movies.AnyByGenreAsync(id))
            return ServiceResult<bool>.Failure(ServiceError.Conflict,
                "The genre is used by one or more movies and cannot be deleted.");

        return await unitOfWork.Genres.StageDeleteAsync(id)
            ? ServiceResult<bool>.Success(true)
            : ServiceResult<bool>.Failure(ServiceError.NotFound, "The genre does not exist.");
    }
}
