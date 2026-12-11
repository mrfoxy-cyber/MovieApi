using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Core.Pagination;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;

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
                var movie = await unitOfWork.Movies.GetForUpdateAsync(id);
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

                var proposedMovie = new Movie { Title = title, Genre = genre };
                var castError = ValidateCastLimit(proposedMovie, movie.Actors.Count);
                if (castError is not null) return castError;
                if (movie.Details?.Budget is Budget budget)
                {
                    var budgetError = ValidateBudgetLimit(proposedMovie, budget.Amount, budget.Currency.Name);
                    if (budgetError is not null) return budgetError;
                }

                movie.Title = title;
                movie.Year = request.Year;
                movie.GenreId = genre.Id;
                movie.Genre = genre;
                movie.Duration = request.Duration;

                await unitOfWork.SaveChangesAsync();
                return ServiceResult<MovieDTO>.Success(DtoMapper.ToMovieDTO(movie));
            });

        public Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, JsonPatchDocument<MoviePatchDTO> patchDocument)
            => unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                var movie = await unitOfWork.Movies.GetForUpdateAsync(id);
                if (movie is null)
                    return ServiceResult<MovieDTO>.Failure(ServiceError.NotFound, "The movie does not exist.");

                var target = new MoviePatchDTO
                {
                    Movie = new MovieUpdateDTO
                    {
                        Title = movie.Title, Year = movie.Year, GenreId = movie.GenreId, Duration = movie.Duration
                    },
                    Details = new MovieDetailsPatchFields
                    {
                        Synopsis = movie.Details?.Synopsis, LanguageId = movie.Details?.LanguageId,
                        BudgetAmount = movie.Details?.Budget.Amount, CurrencyId = movie.Details?.Budget.CurrencyId
                    }
                };

                foreach (var operation in patchDocument.Operations)
                {
                    if (operation.op != "replace" || operation.path is null ||
                        operation.path.Count(character => character == '/') != 2)
                        return InvalidPatch("Use replace with an individual movie or details field.");
                }

                string? patchError = null;
                patchDocument.ApplyTo(target, error => patchError = error.ErrorMessage);
                if (patchError is not null)
                    return InvalidPatch(patchError);

                var fields = target.Movie;
                var errors = new List<ValidationResult>();
                if (!Validator.TryValidateObject(fields, new ValidationContext(fields), errors, true))
                    return InvalidPatch(errors[0].ErrorMessage!, errors[0].MemberNames.FirstOrDefault());

                var title = fields.Title.Trim();
                if (title != movie.Title && await ConflictsWithExistingMovieAsync(title, id))
                    return ServiceResult<MovieDTO>.Failure(ServiceError.Conflict, $"A movie with the title '{title}' already exists.", "Title");

                var genre = fields.GenreId == movie.GenreId ? movie.Genre : await unitOfWork.Genres.GetGenreAsync(fields.GenreId);
                if (genre is null)
                    return InvalidPatch("The genre does not exist.", "GenreId");

                var proposedMovie = new Movie { Title = title, Genre = genre };
                var castError = ValidateCastLimit(proposedMovie, movie.Actors.Count);
                if (castError is not null) return castError;

                var changesDetails = patchDocument.Operations.Any(op =>
                    op.path.StartsWith("/details/", StringComparison.OrdinalIgnoreCase));
                if (changesDetails || movie.Details is not null && genre.Id != movie.GenreId)
                {
                    var error = await UpdatePatchedDetailsAsync(movie, proposedMovie, target.Details);
                    if (error is not null) return error;
                }

                movie.Title = title;
                movie.Year = fields.Year;
                movie.Duration = fields.Duration;
                movie.Genre = genre;
                movie.GenreId = genre.Id;
                await unitOfWork.SaveChangesAsync();
                return ServiceResult<MovieDTO>.Success(DtoMapper.ToMovieDTO(movie));
            });

        private static ServiceResult<MovieDTO> InvalidPatch(string message, string? field = null) =>
            ServiceResult<MovieDTO>.Failure(ServiceError.Validation, message, field);

        private static ServiceResult<MovieDTO>? ValidateCastLimit(Movie proposedMovie, int actorCount) =>
            proposedMovie.CastLimit is int limit && actorCount > limit
                ? ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    $"A {proposedMovie.Genre.Name} movie can have at most {limit} actors.", nameof(MovieUpdateDTO.GenreId))
                : null;

        private static ServiceResult<MovieDTO>? ValidateBudgetLimit(Movie proposedMovie, decimal amount, string currency) =>
            proposedMovie.GetBudgetLimit(currency) is decimal limit && amount > limit
                ? ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    $"A {proposedMovie.Genre.Name} budget cannot exceed {limit} {currency}.", nameof(MovieDetailsPatchFields.BudgetAmount))
                : null;

        private async Task<ServiceResult<MovieDTO>?> UpdatePatchedDetailsAsync(
            Movie movie, Movie proposedMovie, MovieDetailsPatchFields fields)
        {
            if (string.IsNullOrWhiteSpace(fields.Synopsis) || fields.LanguageId is not int languageId ||
                fields.BudgetAmount is not decimal amount || fields.CurrencyId is not int currencyId)
                return InvalidPatch("Movie details require a synopsis, languageId, budgetAmount and currencyId.", "Details");
            if (amount < 0 || amount > 99_999_999_999_999.9999m || decimal.Round(amount, 4) != amount)
                return InvalidPatch("Budget must be nonnegative and fit decimal(18,4).", "BudgetAmount");

            var details = movie.Details;
            var language = details?.LanguageId == languageId ? details.Language : await unitOfWork.Movies.GetLanguageAsync(languageId);
            if (language is null) return InvalidPatch("The language does not exist.", "LanguageId");
            var budget = details?.Budget;
            var currency = budget?.CurrencyId == currencyId ? budget.Currency : await unitOfWork.Movies.GetCurrencyAsync(currencyId);
            if (currency is null) return InvalidPatch("The currency does not exist.", "CurrencyId");
            var budgetError = ValidateBudgetLimit(proposedMovie, amount, currency.Name);
            if (budgetError is not null) return budgetError;

            budget ??= new Budget();
            budget.Amount = amount;
            budget.Currency = currency;
            budget.CurrencyId = currencyId;
            if (details is null)
                movie.Details = new MovieDetails { Synopsis = fields.Synopsis, Language = language, LanguageId = languageId, Budget = budget };
            else
            {
                details.Synopsis = fields.Synopsis;
                details.Language = language;
                details.LanguageId = languageId;
                details.Budget = budget;
            }
            return null;
        }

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
