using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;
using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Text;

namespace MovieAPI.Services
{
    public class ReviewService(IUnitOfwork unitOfWork) : IReviewService
    {
        public Task<PagedResult<ReviewDTO>> GetAllReviewsAsync(PagingParameters paging)
        {
            return GetReviewPageAsync(paging);
        }

        public async Task<ReviewDTO?> GetReviewByIdAsync(int id)
        {
            var review = await unitOfWork.Reviews.GetReviewAsync(id);
            return review is null ? null : DtoMapper.ToReviewDTO(review);
        }

        public async Task<ServiceResult<PagedResult<ReviewDTO>>> GetReviewsByMovieIdAsync(int movieId, PagingParameters paging)
        {
            if (!await unitOfWork.Movies.AnyAsync(movieId))
            {
                return ServiceResult<PagedResult<ReviewDTO>>.Failure(ServiceError.NotFound,
                    "The movie does not exist.");
            }

            var page = await GetReviewPageAsync(paging, movieId);
            return ServiceResult<PagedResult<ReviewDTO>>.Success(page);
        }

        private async Task<PagedResult<ReviewDTO>> GetReviewPageAsync(PagingParameters paging, int? movieId = null)
        {
            var page = await unitOfWork.Reviews.GetReviewsAsync(paging, movieId);
            var items = page.Items.Select(DtoMapper.ToReviewDTO).ToList();
            return new PagedResult<ReviewDTO>(items, page.TotalItems, page.CurrentPage, page.PageSize);
        }

        /// <summary>Creates a review for a movie.</summary>
        /// <remarks>
        /// Business rule: A movie can have at most 10 reviews.
        /// Once it has 10, adding another returns a conflict.
        /// </remarks>
        /// 
        //// <param name="movieId">The ID of the movie to review.</param>
        /// <param name="request">The review details.</param>
        //// <returns>A ServiceResult containing the created review or an error.</returns>
        //// <exception cref="ArgumentNullException">Thrown if the request is null.</exception>
        //// <exception cref="ArgumentException">Thrown if the movie does not exist or the reviewer does not exist.</exception>
        //// <exception cref="InvalidOperationException">Thrown if the movie already has 10 reviews.</exception>
        //// <exception cref="ServiceResultException">Thrown if the service result indicates failure.</exception>
        //// <exception cref="Exception">Thrown for any other unexpected errors.</exception>
        public Task<ServiceResult<ReviewDTO>> CreateReviewAsync(int movieId, ReviewCreateDTO request)
            => unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                if (!await unitOfWork.Movies.AnyAsync(movieId))
                {
                    return ServiceResult<ReviewDTO>.Failure(ServiceError.NotFound, "The movie does not exist.");
                }

                var reviews = await unitOfWork.Reviews.GetReviewsAsync(new PagingParameters(), movieId);

                if (reviews.TotalItems >= 10)
                {
                    return ServiceResult<ReviewDTO>.Failure(
                        ServiceError.Conflict,
                        "This movie already has the maximum of 10 reviews.");
                }

                var reviewer = await unitOfWork.Persons.GetPersonAsync(request.ReviewerId);
                if (reviewer is null)
                {
                    return ServiceResult<ReviewDTO>.Failure(ServiceError.Validation,
                        "The reviewer does not exist.", nameof(request.ReviewerId));
                }

                var review = new Review
                {
                    MovieId = movieId,
                    ReviewerId = reviewer.Id,
                    Reviewer = reviewer,
                    Comment = request.Comment,
                    Rating = (Rating)request.Rating
                };

                unitOfWork.Reviews.StageReviewAddition(review);
                await unitOfWork.SaveChangesAsync();
                return ServiceResult<ReviewDTO>.Success(DtoMapper.ToReviewDTO(review));
            });

        public Task<bool> DeleteReviewAsync(int id)
            => unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                var review = await unitOfWork.Reviews.GetReviewAsync(id);
                if (review is null) return false;

                unitOfWork.Reviews.MarkReviewForDeletion(review);
                await unitOfWork.SaveChangesAsync();
                return true;
            });
    }
}
