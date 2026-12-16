using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Contracts.Services
{
    public interface IReviewService
    {
        Task<PagedResult<ReviewDTO>> GetAllReviewsAsync(PagingParameters paging);
        Task<ReviewLookupResult> GetReviewByIdAsync(int id);
        Task<ServiceResult<PagedResult<ReviewDTO>>> GetReviewsByMovieIdAsync(int movieId, PagingParameters paging);
        Task<ServiceResult<ReviewDTO>> CreateReviewAsync(int movieId, ReviewCreateDTO request);
        Task<bool> DeleteReviewAsync(int id);
    }
}
