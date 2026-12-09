using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Services
{
    public class MovieService(IUnitOfwork unitOfWork) : IMovieService
    {
        public async Task<PagedResult<MovieDTO>> GetMoviesAsync(
                                                                string? genre = null,
                                                                int? year = null,
                                                                string? actor = null,
                                                                PagingParameters? paging = null)
        {
            var moviePage = await unitOfWork.Movies.GetFilteredAsync(
                genre, year, actor, paging ?? new PagingParameters());

            var movieDtos = moviePage.Items.Select(DtoMapper.ToMovieDTO).ToList();

            return new PagedResult<MovieDTO>(
                movieDtos,
                moviePage.TotalItems,
                moviePage.CurrentPage,
                moviePage.PageSize);
        }

        public async Task<MovieDTO?> GetMovieByIdAsync(int id)
        {
            var movie = await unitOfWork.Movies.GetAsync(id);
            return movie is null ? null : DtoMapper.ToMovieDTO(movie);
        }

        public async Task<MovieWithActorsDTO?> GetMovieWithActorsAsync(int id)
        {
            var movie = await unitOfWork.Movies.GetWithActorsAsync(id);
            return movie is null ? null : new MovieWithActorsDTO
            {
                Movie = DtoMapper.ToMovieDTO(movie),
                Actors = movie.Actors.Select(DtoMapper.ToActorDTO).ToList()
            };
        }

        public async Task<MovieDetailDTO?> GetMovieDetailsAsync(int id)
        {
            var movie = await unitOfWork.Movies.GetDetailsAsync(id);
            return movie is null ? null : new MovieDetailDTO
            {
                Movie = DtoMapper.ToMovieDTO(movie),
                Details = movie.Details,
                Actors = movie.Actors.Select(DtoMapper.ToActorDTO).ToList(),
                Reviews = movie.Reviews.Select(DtoMapper.ToReviewDTO).ToList()
            };
        }

        public async Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateDTO request)
        {
            var genre = await unitOfWork.Genres.GetGenreAsync(request.GenreId);
            if (genre is null)
            {
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    "The genre does not exist.", nameof(request.GenreId));
            }

            var movie = new Movie
            {
                Title = request.Title,
                Year = request.Year,
                GenreId = genre.Id,
                Genre = genre,
                Duration = request.Duration
            };

            unitOfWork.Movies.StageMovieAddition(movie);
            await unitOfWork.SaveChangesAsync();
            return ServiceResult<MovieDTO>.Success(DtoMapper.ToMovieDTO(movie));
        }

        public async Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request)
        {
            var movie = await unitOfWork.Movies.GetAsync(id);
            if (movie is null)
            {
                return ServiceResult<MovieDTO>.Failure(ServiceError.NotFound, "The movie does not exist.");
            }

            var genre = await unitOfWork.Genres.GetGenreAsync(request.GenreId);
            if (genre is null)
            {
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    "The genre does not exist.", nameof(request.GenreId));
            }

            movie.Title = request.Title;
            movie.Year = request.Year;
            movie.GenreId = genre.Id;
            movie.Genre = genre;
            movie.Duration = request.Duration;

            await unitOfWork.SaveChangesAsync();
            return ServiceResult<MovieDTO>.Success(DtoMapper.ToMovieDTO(movie));
        }

        public async Task<bool> DeleteMovieAsync(int id)
        {
            var movie = await unitOfWork.Movies.GetAsync(id);
            if (movie is null) return false;

            unitOfWork.Movies.MarkMovieForDeletion(movie);
            await unitOfWork.SaveChangesAsync();
            return true;
        }
    }
}
