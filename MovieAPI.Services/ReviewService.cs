using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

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

        public async Task<ServiceResult<ReviewDTO>> CreateReviewAsync(int movieId, ReviewCreateDTO request)
        {
            if (!await unitOfWork.Movies.AnyAsync(movieId))
            {
                return ServiceResult<ReviewDTO>.Failure(ServiceError.NotFound, "The movie does not exist.");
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
        }

        public async Task<bool> DeleteReviewAsync(int id)
        {
            var review = await unitOfWork.Reviews.GetReviewAsync(id);
            if (review is null) return false;

            unitOfWork.Reviews.MarkReviewForDeletion(review);
            await unitOfWork.SaveChangesAsync();
            return true;
        }
    }
}
