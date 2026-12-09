using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Services
{
    public class ReviewService(IUnitOfwork unitOfWork) : IReviewService
    {
        public async Task<IEnumerable<ReviewDTO>> GetAllReviewsAsync()
        {
            var reviews = await unitOfWork.Reviews.GetAllReviewsAsync();
            return reviews.Select(DtoMapper.ToReviewDTO).ToList();
        }

        public async Task<ReviewDTO?> GetReviewByIdAsync(int id)
        {
            var review = await unitOfWork.Reviews.GetReviewAsync(id);
            return review is null ? null : DtoMapper.ToReviewDTO(review);
        }

        public async Task<ServiceResult<IEnumerable<ReviewDTO>>> GetReviewsByMovieIdAsync(int movieId)
        {
            if (!await unitOfWork.Movies.AnyAsync(movieId))
            {
                return ServiceResult<IEnumerable<ReviewDTO>>.Failure(ServiceError.NotFound,
                    "The movie does not exist.");
            }

            var reviews = await unitOfWork.Reviews.GetReviewsByMovieIdAsync(movieId);
            return ServiceResult<IEnumerable<ReviewDTO>>.Success(reviews.Select(DtoMapper.ToReviewDTO).ToList());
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
