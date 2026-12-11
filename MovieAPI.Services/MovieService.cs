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

        /// <summary>Creates a movie.</summary>
        /// <remarks>
        /// Business rule: Movie titles must be unique. If a movie already has the
        /// requested title, return a conflict without saving the new movie.
        /// </remarks>
        public Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateV2DTO request)
            => unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                var title = request.Title.Trim();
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

                if (await ConflictsWithExistingMovieAsync(title))
                {
                    return ServiceResult<MovieDTO>.Failure(
                        ServiceError.Conflict,
                        $"A movie with the title '{title}' already exists.",
                        nameof(request.Title));
                }

                var movie = new Movie
                {
                    Title = title,
                    Year = request.Year,
                    GenreId = genre.Id,
                    Genre = genre,
                    Duration = request.Duration
                };

                unitOfWork.Movies.StageMovieAddition(movie);
                await unitOfWork.SaveChangesAsync();
                return ServiceResult<MovieDTO>.Success(DtoMapper.ToMovieDTO(movie));
            });

        /// <summary>Updates an existing movie.</summary>
        /// <remarks>
        /// Business rule: A movie may keep its current title. If another movie
        /// already has the requested title, return a conflict and leave the movie unchanged.
        /// </remarks>
        public Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request)
            => unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                var title = request.Title.Trim();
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

                if (await ConflictsWithExistingMovieAsync(title, currentMovieId: id))
                {
                    return ServiceResult<MovieDTO>.Failure(
                        ServiceError.Conflict,
                        $"A movie with the title '{title}' already exists.",
                        nameof(request.Title));
                }

                movie.Title = title;
                movie.Year = request.Year;
                movie.GenreId = genre.Id;
                movie.Genre = genre;
                movie.Duration = request.Duration;

                await unitOfWork.SaveChangesAsync();
                return ServiceResult<MovieDTO>.Success(DtoMapper.ToMovieDTO(movie));
            });

        public Task<bool> DeleteMovieAsync(int id)
            => unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                var movie = await unitOfWork.Movies.GetAsync(id);
                if (movie is null) return false;

                unitOfWork.Movies.MarkMovieForDeletion(movie);
                await unitOfWork.SaveChangesAsync();
                return true;
            });

        /// <summary>Checks whether another movie already uses the requested title.</summary>
        private async Task<bool> ConflictsWithExistingMovieAsync(string title, int? currentMovieId = null)
        {
            var matches = await unitOfWork.Movies.GetFilteredAsync(
                genre: null,
                year: null,
                actor: null,
                title: title,
                paging: new PagingParameters { PageSize = 2 });

            return matches.Items.Any(movie => movie.Id != currentMovieId);
        }
    }
}
