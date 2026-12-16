using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Services.Validation;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

/// <summary>Handles review lookups, creation and permanent deletion for a movie.</summary>
/// <remarks>
/// Reaching the active review limit still allows a new rating. The unit of work decides which reviews
/// stay visible after SQL assigns the new ID and timestamp. Using the same refresh after deletions and
/// year corrections keeps visibility consistent across operations that start in different services.
/// </remarks>
internal sealed class ReviewService(IUnitOfwork unitOfWork) : IReviewService
{
    public Task<PagedResult<ReviewDTO>> GetAllReviewsAsync(PagingParameters paging) =>
        unitOfWork.Reviews.GetReviewsAsync(paging);

    /// <summary>Preserve the distinction between an archived review and an unknown ID so clients can tell why content is unavailable.</summary>
    public Task<ReviewLookupResult> GetReviewByIdAsync(int id) => unitOfWork.Reviews.GetReviewAsync(id);

    /// <summary>Check that the parent movie exists before requesting a page of active reviews.</summary>
    /// <remarks>The extra lookup distinguishes a missing movie from an existing film with no visible reviews or a page beyond the last result.</remarks>
    public async Task<ServiceResult<PagedResult<ReviewDTO>>> GetReviewsByMovieIdAsync(int movieId, PagingParameters paging)
    {
        if (!await unitOfWork.Movies.AnyAsync(movieId))
            return ServiceResult<PagedResult<ReviewDTO>>.NotFound(ErrorMessages.MovieNotFound);

        var page = await unitOfWork.Reviews.GetReviewsAsync(paging, movieId);
        return ServiceResult<PagedResult<ReviewDTO>>.Success(page);
    }

    /// <summary>Check the movie named by the route and the reviewer supplied in the body before staging the review.</summary>
    /// <remarks>
    /// A missing movie makes the target unavailable. An unknown reviewer is a field error the caller can
    /// correct. The service returns a deferred result so the controller can use the generated review ID.
    /// </remarks>
    [UnitOfWork]
    public async Task<ServiceResult<ReviewDTO>> CreateReviewAsync(int movieId, ReviewCreateDTO request)
    {
        if (!await unitOfWork.Movies.AnyAsync(movieId))
            return ServiceResult<ReviewDTO>.NotFound(ErrorMessages.MovieNotFound);

        var errors = ValidationService.ValidateInput(request);
        if (errors.Count != 0) return ServiceResult<ReviewDTO>.InvalidInput(errors);

        var reviewer = await unitOfWork.Persons.GetPersonAsync(request.ReviewerId);
        if (reviewer is null)
            return ServiceResult<ReviewDTO>.Failure(ServiceError.Validation,
                ErrorMessages.ReviewerNotFound, nameof(request.ReviewerId));

        var createResult = await unitOfWork.Reviews.StageInsertAsync(movieId,
            new ReviewWrite(request.ReviewerId, request.Rating, request.Comment));
        return ServiceResult<ReviewDTO>.SuccessAfterSave(createResult);
    }

    /// <summary>Delete the rating permanently. If it occupied an active slot, the same transaction can restore an eligible archived review.</summary>
    [UnitOfWork]
    public async Task<ServiceResult<bool>> DeleteReviewAsync(int id) =>
        await unitOfWork.Reviews.StageDeleteAsync(id)
            ? ServiceResult<bool>.Success(true)
            : ServiceResult<bool>.NotFound(ErrorMessages.ReviewNotFound);
}
