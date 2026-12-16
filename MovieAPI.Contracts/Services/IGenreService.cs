using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Contracts.Services
{
    public interface IGenreService
    {
        Task<PagedResult<GenreDTO>> GetAllGenresAsync(PagingParameters pagingParameters);
        Task<GenreDTO?> GetGenreByIdAsync(int id);
        Task<ServiceResult<GenreDTO>> CreateGenreAsync(GenreCreateDTO request);
        Task<ServiceResult<GenreDTO>> UpdateGenreAsync(int id, GenreUpdateDTO request);
        Task<ServiceResult<bool>> DeleteGenreAsync(int id);
    }
}
