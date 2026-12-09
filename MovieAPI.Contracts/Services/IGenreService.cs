using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Core.DTOs;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Contracts.Services
{
    public interface IGenreService
    {
        Task<PagedResult<GenreDTO>> GetAllGenresAsync(PagingParameters pagingParameters);
        Task<GenreDTO?> GetGenreByIdAsync(int id);
        Task<ServiceResult<GenreDTO>> CreateGenreAsync(GenreWriteDTO request);
        Task<ServiceResult<GenreDTO>> UpdateGenreAsync(int id, GenreWriteDTO request);
        Task<ServiceResult<bool>> DeleteGenreAsync(int id);
    }
}
