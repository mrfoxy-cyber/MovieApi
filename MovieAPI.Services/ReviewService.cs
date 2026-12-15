using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

internal sealed class ReviewService(IUnitOfwork unitOfWork) : IReviewService
{
    public Task<PagedResult<ReviewDTO>> GetAllReviewsAsync(PagingParameters paging) =>
        unitOfWork.Reviews.GetReviewsAsync(paging);

    public Task<ReviewDTO?> GetReviewByIdAsync(int id) => unitOfWork.Reviews.GetReviewAsync(id);

    public async Task<ServiceResult<PagedResult<ReviewDTO>>> GetReviewsByMovieIdAsync(int movieId, PagingParameters paging)
    {
        if (!await unitOfWork.Movies.AnyAsync(movieId))
            return ServiceResult<PagedResult<ReviewDTO>>.Failure(ServiceError.NotFound,
                ErrorMessages.MovieNotFound);

        var page = await unitOfWork.Reviews.GetReviewsAsync(paging, movieId);
        return ServiceResult<PagedResult<ReviewDTO>>.Success(page);
    }

    [UnitOfWork]
    public async Task<ServiceResult<ReviewDTO>> CreateReviewAsync(int movieId, ReviewCreateDTO request)
    {
        if (!await unitOfWork.Movies.AnyAsync(movieId))
            return ServiceResult<ReviewDTO>.Failure(ServiceError.NotFound, ErrorMessages.MovieNotFound);

        // BR-003 start
        // BR-003 notes: Count all reviews, not just the items on the current page.
        var reviews = await unitOfWork.Reviews.GetReviewsAsync(new PagingParameters(), movieId);
        if (reviews.TotalItems >= 10)
            return ServiceResult<ReviewDTO>.Failure(ServiceError.Conflict,
                ErrorMessages.MovieReviewLimitReached);
        // BR-003 finish

        var reviewer = await unitOfWork.Persons.GetPersonAsync(request.ReviewerId);
        if (reviewer is null)
            return ServiceResult<ReviewDTO>.Failure(ServiceError.Validation,
                ErrorMessages.ReviewerNotFound, nameof(request.ReviewerId));

        var createResult = await unitOfWork.Reviews.StageInsertAsync(movieId, request);
        return ServiceResult<ReviewDTO>.SuccessAfterSave(createResult);
    }

    [UnitOfWork]
    public Task<bool> DeleteReviewAsync(int id) => unitOfWork.Reviews.StageDeleteAsync(id);
}
