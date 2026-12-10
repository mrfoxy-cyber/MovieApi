using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Core.Pagination;
using System.Reflection;

namespace MovieAPI.Services
{
    public class MovieService(IUnitOfwork unitOfWork) : IMovieService
    {
        public async Task<PagedResult<MovieDTO>> GetMoviesAsync(
                                                                string? genre = null,
                                                                int? year = null,
                                                                string? actor = null,
                                                                string? title = null,
                                                                PagingParameters? paging = null)
        {
            var moviePage = await unitOfWork.Movies.GetFilteredAsync(
                genre, year, actor, title, paging ?? new PagingParameters());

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

        public async Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateV2DTO request)
        {

            var genreName = request.Genre?.Trim();

            // Determine the genre based on the provided GenreId or Genre name
            // Switch expression is used to handle different scenarios for genre retrieval.
            Genre? genre = request.GenreId switch
            {
                int id => await unitOfWork.Genres.GetGenreAsync(id),
                null when !string.IsNullOrEmpty(genreName)
                    => await unitOfWork.Genres.GetGenreByNameAsync(genreName),
                _ => null
            };

            switch (genre)
            {
                case null when request.GenreId is int id:
                    return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                        $"No genre exists with ID {id}.", nameof(request.GenreId));

                case null when !string.IsNullOrEmpty(genreName):
                    return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                        $"The genre '{genreName}' does not exist.", nameof(request.Genre));

                case null:
                    return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                        "Provide a genre name or a genre ID.", nameof(request.Genre));

                case Genre found when request.GenreId.HasValue &&
                          !string.IsNullOrEmpty(genreName) &&
                          !string.Equals(found.Name, genreName, StringComparison.OrdinalIgnoreCase):
                    return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                        $"Genre ID {found.Id} belongs to '{found.Name}', but you sent '{genreName}'.",
                        nameof(request.Genre));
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
