using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Core.DTOs;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Contracts.Services
{
    public interface IReviewService
    {
        Task<IEnumerable<ReviewDTO>> GetAllReviewsAsync();
        Task<ReviewDTO?> GetReviewByIdAsync(int id);
        Task<ServiceResult<IEnumerable<ReviewDTO>>> GetReviewsByMovieIdAsync(int movieId);
        Task<ServiceResult<ReviewDTO>> CreateReviewAsync(int movieId, ReviewCreateDTO request);
        Task<bool> DeleteReviewAsync(int id);
    }
}
