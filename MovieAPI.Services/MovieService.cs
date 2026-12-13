using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Core.Pagination;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;

namespace MovieAPI.Services
{
    internal sealed class MovieService(IUnitOfwork unitOfWork) : IMovieService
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

        /// <summary>Creates a movie.</summary>
        /// <remarks>
        /// Business rule: Movie titles must be unique. If a movie already has the
        /// requested title, return a conflict without saving the new movie.
        /// </remarks>
        [UnitOfWork]
        public async Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateV2DTO request)
        {
            var inputError = PatchService.ValidateFields(request);
            if (inputError is not null)
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation, inputError.ErrorMessage!,
                    inputError.MemberNames.FirstOrDefault());

            Genre? genre;
            if (request.GenreId is int id)
            {
                genre = await unitOfWork.Genres.GetGenreAsync(id);
                if (genre is null)
                    return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                        $"No genre exists with ID {id}.", nameof(request.GenreId));

                if (!string.IsNullOrEmpty(request.Genre) &&
                    !string.Equals(genre.Name, request.Genre, StringComparison.OrdinalIgnoreCase))
                    return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                        $"Genre ID {id} belongs to '{genre.Name}', but you sent '{request.Genre}'.", nameof(request.Genre));
            }
            else
            {
                // The create request requires a genre name when it has no ID.
                genre = await unitOfWork.Genres.GetGenreByNameAsync(request.Genre!);
                if (genre is null)
                    return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                        $"The genre '{request.Genre}' does not exist.", nameof(request.Genre));
            }

            var movie = new Movie
            {
                Title = request.Title,
                Year = request.Year,
                Duration = request.Duration,
                Genre = genre,
                GenreId = genre.Id
            };
            var error = await MovieDraft.ValidateFullMovieAsync(unitOfWork.Movies, movie);
            if (error is not null) return error;

            unitOfWork.Movies.StageMovieAddition(movie);
            return ServiceResult<MovieDTO>.SuccessAfterSave(() => DtoMapper.ToMovieDTO(movie));
        }

        /// <summary>Updates an existing movie.</summary>
        /// <remarks>
        /// Business rule: A movie may keep its current title. If another movie
        /// already has the requested title, return a conflict and leave the movie unchanged.
        /// </remarks>
        [UnitOfWork]
        public async Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request)
        {
            var movie = await unitOfWork.Movies.GetForUpdateAsync(id);
            if (movie is null)
            {
                return ServiceResult<MovieDTO>.Failure(ServiceError.NotFound, "The movie does not exist.");
            }

            var draft = MovieDraft.ForUpdate(movie, request);
            var error = await draft.ValidateMovieDraftAsync(unitOfWork);
            if (error is not null) return error;

            draft.Apply();
            return ServiceResult<MovieDTO>.Success(DtoMapper.ToMovieDTO(movie));
        }

        [UnitOfWork]
        public async Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, JsonPatchDocument<MoviePatchDTO> patchDocument)
        {
            var movie = await unitOfWork.Movies.GetForUpdateAsync(id);
            if (movie is null)
                return ServiceResult<MovieDTO>.Failure(ServiceError.NotFound, "The movie does not exist.");

            var draft = MovieDraft.ForPatch(movie, patchDocument);
            var error = await draft.ValidateMovieDraftAsync(unitOfWork);
            if (error is not null) return error;

            draft.Apply();
            return ServiceResult<MovieDTO>.Success(DtoMapper.ToMovieDTO(movie));
        }

        [UnitOfWork]
        public async Task<bool> DeleteMovieAsync(int id)
        {
            var movie = await unitOfWork.Movies.GetAsync(id);
            if (movie is null) return false;

            unitOfWork.Movies.MarkMovieForDeletion(movie);
            return true;
        }
    }
}
