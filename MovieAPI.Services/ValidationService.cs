using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.ServiceResults;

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
                    $"No genre exists with ID {id}.", nameof(request.GenreId));

            case null:
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    $"The genre '{request.Genre}' does not exist.", nameof(request.Genre));

            case GenreDTO found when request.GenreId.HasValue && !string.IsNullOrEmpty(request.Genre) &&
                !string.Equals(found.Name, request.Genre, StringComparison.OrdinalIgnoreCase):
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    $"Genre ID {found.Id} belongs to '{found.Name}', but you sent '{request.Genre}'.", nameof(request.Genre));

            default:
                return null;
        }
    }

    internal static async Task<ServiceResult<MovieDTO>?> ValidateUniqueTitleAsync(
        IMovieRepository movies, string title, int? currentMovieId)
    {
        if (await movies.TitleExistsAsync(title, currentMovieId))
            return ServiceResult<MovieDTO>.Failure(ServiceError.Conflict,
                $"A movie with the title '{title}' already exists.", nameof(MovieDTO.Title));

        return null;
    }

    internal static ServiceResult<MovieDTO>? ValidateDetailFields(MovieDTO fields)
    {
        switch (fields)
        {
            case { LanguageId: null }:
                return InvalidMovie("Language ID is required.", nameof(fields.LanguageId));

            case { CurrencyId: null }:
                return InvalidMovie("Currency ID is required.", nameof(fields.CurrencyId));

            case { BudgetAmount: null }:
                return InvalidMovie("Budget amount is required.", nameof(fields.BudgetAmount));

            case var _ when string.IsNullOrWhiteSpace(fields.Synopsis):
                return InvalidMovie("Synopsis is required.", nameof(fields.Synopsis));

            case { BudgetAmount: < 0 }:
                return InvalidMovie("Budget amount cannot be negative.", nameof(fields.BudgetAmount));

            case { BudgetAmount: > 99_999_999_999_999.9999m }:
                return InvalidMovie("Budget amount cannot exceed 99,999,999,999,999.9999.", nameof(fields.BudgetAmount));

            case { BudgetAmount: decimal value } when decimal.Round(value, 4) != value:
                return InvalidMovie("Budget amount can have at most four decimal places.", nameof(fields.BudgetAmount));
        }

        return null;
    }

    internal static ServiceResult<MovieDTO> InvalidMovie(string message, string? field = null) =>
        ServiceResult<MovieDTO>.Failure(ServiceError.Validation, message, field);

    internal static ServiceResult<MovieDTO>? ValidateCastLimit(MovieDTO proposedMovie, int actorCount)
    {
        if (string.Equals(proposedMovie.Genre, "Documentary", StringComparison.OrdinalIgnoreCase) && actorCount > 10)
            return InvalidMovie("A Documentary movie can have at most 10 actors.", nameof(MovieDTO.GenreId));
        return null;
    }

    internal static ServiceResult<MovieDTO>? ValidateBudgetLimit(MovieDTO proposedMovie, decimal amount, string currency)
    {
        if (string.Equals(proposedMovie.Genre, "Documentary", StringComparison.OrdinalIgnoreCase) &&
            currency.ToUpperInvariant() is "SEK" or "USD" or "EUR" && amount > 1_000_000m)
            return InvalidMovie($"A Documentary budget cannot exceed 1000000 {currency}.", nameof(MovieDTO.BudgetAmount));
        return null;
    }
}

