using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

internal static class ValidationService
{
    public static ValidationResult? ValidateFields(object request)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);
        return errors.FirstOrDefault();
    }

    internal static ServiceResult<MovieDTO>? ValidateCreateGenre(MovieDTO request, GenreDTO? genre)
    {
        switch (genre)
        {
            case null when request.GenreId is int id:
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    ErrorMessages.GenreIdNotFound(id), nameof(request.GenreId));

            case null:
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    ErrorMessages.GenreNameNotFound(request.Genre), nameof(request.Genre));

            case GenreDTO found when request.GenreId.HasValue && !string.IsNullOrEmpty(request.Genre) &&
                !string.Equals(found.Name, request.Genre, StringComparison.OrdinalIgnoreCase):
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    ErrorMessages.GenreIdentityMismatch(found.Id, found.Name, request.Genre), nameof(request.Genre));

            default:
                return null;
        }
    }

    internal static async Task<ServiceResult<MovieDTO>?> ValidateUniqueTitleAsync(
        IMovieRepository movies, string title, int? currentMovieId)
    {
        // BR-001 start
        // BR-001 notes: Exclude the current movie so it can keep its own title.
        if (await movies.TitleExistsAsync(title, currentMovieId))
            return ServiceResult<MovieDTO>.Failure(ServiceError.Conflict,
                ErrorMessages.DuplicateMovieTitle(title), nameof(MovieDTO.Title));
        // BR-001 finish

        return null;
    }

    internal static ServiceResult<MovieDTO>? ValidateDetailFields(MovieDTO fields, BusinessRuleSettings settings)
    {
        switch (fields)
        {
            case { LanguageId: null }:
                return InvalidMovie(ErrorMessages.LanguageIdRequired, nameof(fields.LanguageId));

            case { CurrencyId: null }:
                return InvalidMovie(ErrorMessages.CurrencyIdRequired, nameof(fields.CurrencyId));

            case { BudgetAmount: null }:
                return InvalidMovie(ErrorMessages.BudgetAmountRequired, nameof(fields.BudgetAmount));

            case var _ when string.IsNullOrWhiteSpace(fields.Synopsis):
                return InvalidMovie(ErrorMessages.SynopsisRequired, nameof(fields.Synopsis));

            // BR-008 start
            case { BudgetAmount: < 0 }:
                return InvalidMovie(ErrorMessages.BudgetAmountNegative, nameof(fields.BudgetAmount));

            case { BudgetAmount: decimal amount } when amount < settings.MinMovieBudget:
                return InvalidMovie(ErrorMessages.BudgetBelowMinimum(settings.MinMovieBudget), nameof(fields.BudgetAmount));
            // BR-008 finish

            case { BudgetAmount: > 99_999_999_999_999.9999m }:
                return InvalidMovie(ErrorMessages.BudgetAmountTooLarge, nameof(fields.BudgetAmount));

            case { BudgetAmount: decimal value } when decimal.Round(value, 4) != value:
                return InvalidMovie(ErrorMessages.BudgetAmountTooPrecise, nameof(fields.BudgetAmount));
        }

        return null;
    }

    internal static ServiceResult<MovieDTO> InvalidMovie(string message, string? field = null) =>
        ServiceResult<MovieDTO>.Failure(ServiceError.Validation, message, field);

    internal static ServiceResult<MovieDTO>? ValidateCastLimit(MovieDTO proposedMovie, BusinessRuleSettings settings)
    {
        // BR-005 start
        if (settings.GetCastLimit(proposedMovie.Genre) is int limit && proposedMovie.Actors.Count > limit)
            return InvalidMovie(ErrorMessages.DocumentaryActorLimitReached(limit), nameof(MovieDTO.GenreId));
        // BR-005 finish
        return null;
    }

    internal static ServiceResult<MovieDTO>? ValidateBudgetLimit(MovieDTO proposedMovie, BusinessRuleSettings settings)
    {
        // BR-006 start
        // BR-006 notes: Compare the original amount without converting between currencies.
        var currency = proposedMovie.Currency!;
        if (settings.GetBudgetLimit(proposedMovie.Genre, currency) is decimal limit && proposedMovie.BudgetAmount > limit)
            return InvalidMovie(ErrorMessages.DocumentaryBudgetLimitExceeded(currency, limit), nameof(MovieDTO.BudgetAmount));
        // BR-006 finish
        return null;
    }
}

