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
        Task<PagedResult<MovieDTO>> GetMoviesAsync(string? genre = null, int? year = null, string? actor = null, string? title = null, PagingParameters? paging = null);
        Task<MovieDTO?> GetMovieByIdAsync(int id);
        Task<MovieWithActorsDTO?> GetMovieWithActorsAsync(int id);
        Task<MovieDetailDTO?> GetMovieDetailsAsync(int id);
        Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateV2DTO request);
        Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request);
        Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, JsonPatchDocument<MoviePatchDTO> patchDocument);
        Task<bool> DeleteMovieAsync(int id);
    }
}
