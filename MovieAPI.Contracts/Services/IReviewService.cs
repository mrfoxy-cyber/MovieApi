using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;

namespace MovieAPI.Contracts.Services
{
    public interface IReviewService
    {
        Task<PagedResult<ReviewDTO>> GetAllReviewsAsync(PagingParameters paging);
        Task<ReviewLookupResult> GetReviewByIdAsync(int id);
        Task<ServiceResult<PagedResult<ReviewDTO>>> GetReviewsByMovieIdAsync(int movieId, PagingParameters paging);
        Task<ServiceResult<ReviewDTO>> CreateReviewAsync(int movieId, ReviewCreateDTO request);
        Task<ServiceResult<bool>> DeleteReviewAsync(int id);
    }
}
