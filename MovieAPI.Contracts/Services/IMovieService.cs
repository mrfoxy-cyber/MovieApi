using System;
using System.Collections.Generic;
using System.Text;

using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Contracts.Services
{
    public interface IMovieService
    {
        Task<PagedResult<MovieSummaryDTO>> GetMoviesAsync(string? genre = null, int? year = null, string? actor = null, string? title = null, PagingParameters? paging = null);
        Task<MovieDTO?> GetMovieByIdAsync(int id);
        Task<MovieDTO?> GetMovieWithActorsAsync(int id);
        Task<MovieDetailDTO?> GetMovieDetailsAsync(int id);
        Task<ServiceResult<bool>> PutMovieDetailsAsync(int id, MovieDetailsUpdateDTO request);
        Task<bool> DeleteMovieDetailsAsync(int id);
        Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateDTO request);
        Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request);
        Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, JsonPatchDocument<MovieDTO> patchDocument);
        Task<bool> DeleteMovieAsync(int id);
    }
}
