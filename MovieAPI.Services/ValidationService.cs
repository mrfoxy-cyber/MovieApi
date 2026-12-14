using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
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
        if (await movies.TitleExistsAsync(title, currentMovieId))
            return ServiceResult<MovieDTO>.Failure(ServiceError.Conflict,
                ErrorMessages.DuplicateMovieTitle(title), nameof(MovieDTO.Title));

        return null;
    }

    internal static ServiceResult<MovieDTO>? ValidateDetailFields(MovieDTO fields)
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

            case { BudgetAmount: < 0 }:
                return InvalidMovie(ErrorMessages.BudgetAmountNegative, nameof(fields.BudgetAmount));

            case { BudgetAmount: > 99_999_999_999_999.9999m }:
                return InvalidMovie(ErrorMessages.BudgetAmountTooLarge, nameof(fields.BudgetAmount));

            case { BudgetAmount: decimal value } when decimal.Round(value, 4) != value:
                return InvalidMovie(ErrorMessages.BudgetAmountTooPrecise, nameof(fields.BudgetAmount));
        }

        return null;
    }

    internal static ServiceResult<MovieDTO> InvalidMovie(string message, string? field = null) =>
        ServiceResult<MovieDTO>.Failure(ServiceError.Validation, message, field);

    internal static ServiceResult<MovieDTO>? ValidateCastLimit(MovieDTO proposedMovie, int actorCount)
    {
        if (string.Equals(proposedMovie.Genre, "Documentary", StringComparison.OrdinalIgnoreCase) && actorCount > 10)
            return InvalidMovie(ErrorMessages.DocumentaryActorLimitReached, nameof(MovieDTO.GenreId));
        return null;
    }

    internal static ServiceResult<MovieDTO>? ValidateBudgetLimit(MovieDTO proposedMovie, decimal amount, string currency)
    {
        if (string.Equals(proposedMovie.Genre, "Documentary", StringComparison.OrdinalIgnoreCase) &&
            currency.ToUpperInvariant() is "SEK" or "USD" or "EUR" && amount > 1_000_000m)
            return InvalidMovie(ErrorMessages.DocumentaryBudgetLimitExceeded(currency), nameof(MovieDTO.BudgetAmount));
        return null;
    }
}

