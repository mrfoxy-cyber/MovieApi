using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Core.DTOs;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Contracts.Services
{
    public interface IMovieService
    {
        Task<IEnumerable<MovieDTO>> GetMoviesAsync(string? genre = null, int? year = null, string? actor = null);
        Task<MovieDTO?> GetMovieByIdAsync(int id);
        Task<MovieWithActorsDTO?> GetMovieWithActorsAsync(int id);
        Task<MovieDetailDTO?> GetMovieDetailsAsync(int id);
        Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateDTO request);
        Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request);
        Task<bool> DeleteMovieAsync(int id);
    }
}
