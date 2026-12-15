using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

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
                ErrorMessages.GenreNameRequired, nameof(request.Name)));

        var createResult = unitOfWork.Genres.StageInsert(request);
        return Task.FromResult(ServiceResult<GenreDTO>.SuccessAfterSave(createResult));
    }

    [UnitOfWork]
    public async Task<ServiceResult<GenreDTO>> UpdateGenreAsync(int id, GenreWriteDTO request)
    {
        if (await unitOfWork.Genres.GetGenreAsync(id) is null)
            return ServiceResult<GenreDTO>.Failure(ServiceError.NotFound, ErrorMessages.GenreNotFound);

        if (string.IsNullOrWhiteSpace(request.Name))
            return ServiceResult<GenreDTO>.Failure(ServiceError.Validation,
                ErrorMessages.GenreNameRequired, nameof(request.Name));

        if (BusinessRuleSettings.IsDocumentary(request.Name))
        {
            var settings = await unitOfWork.GetBusinessRuleSettingsAsync();
            var stats = await unitOfWork.Genres.GetMovieStatsByCurrencyAsync(id);
            // BR-005 start
            if (stats.Any(group => group.LargestCast > settings.MaxActorsPerDocumentary))
                return ServiceResult<GenreDTO>.Failure(ServiceError.Conflict,
                    ErrorMessages.DocumentaryActorLimitReached(settings.MaxActorsPerDocumentary));
            // BR-005 finish

            // BR-006 start
            foreach (var group in stats)
            {
                if (group.Currency is { } currency && settings.GetBudgetLimit(request.Name, currency) is decimal limit
                    && group.LargestBudget > limit)
                    return ServiceResult<GenreDTO>.Failure(ServiceError.Conflict,
                        ErrorMessages.DocumentaryBudgetLimitExceeded(currency, limit));
            }
            // BR-006 finish
        }

        var updated = await unitOfWork.Genres.StageUpdateAsync(id, request);
        return updated is null
            ? ServiceResult<GenreDTO>.Failure(ServiceError.NotFound, ErrorMessages.GenreNotFound)
            : ServiceResult<GenreDTO>.Success(updated);
    }

    [UnitOfWork]
    public async Task<ServiceResult<bool>> DeleteGenreAsync(int id)
    {
        if (await unitOfWork.Genres.GetGenreAsync(id) is null)
            return ServiceResult<bool>.Failure(ServiceError.NotFound, ErrorMessages.GenreNotFound);

        // BR-010 start
        if (await unitOfWork.Movies.AnyByGenreAsync(id))
            return ServiceResult<bool>.Failure(ServiceError.Conflict,
                ErrorMessages.GenreInUse);
        // BR-010 finish

        return await unitOfWork.Genres.StageDeleteAsync(id)
            ? ServiceResult<bool>.Success(true)
            : ServiceResult<bool>.Failure(ServiceError.NotFound, ErrorMessages.GenreNotFound);
    }
}
