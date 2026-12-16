using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.Validation;

/// <summary>Check a written synopsis or a complete group of requested movie details.</summary>
internal static class MovieDetailsValidation
{
    internal static ValidationError? ValidateSynopsis(string? synopsis) =>
        string.IsNullOrWhiteSpace(synopsis) ? new ValidationError(ErrorMessages.SynopsisRequired, nameof(MovieDetails.Synopsis)) : null;

    internal static bool HasDetails(IMovieDetailFields fields) =>
        fields.Synopsis is not null || fields.LanguageId is not null ||
        fields.BudgetAmount is not null || fields.CurrencyId is not null;

    // A movie can have no details. Once requested, all four values are needed for staging.
    internal static IEnumerable<ValidationError> ValidateDetails(IMovieDetailFields fields)
    {
        if (fields.LanguageId is null) yield return new ValidationError(ErrorMessages.LanguageIdRequired, nameof(fields.LanguageId));
        if (fields.CurrencyId is null) yield return new ValidationError(ErrorMessages.CurrencyIdRequired, nameof(fields.CurrencyId));
        if (fields.BudgetAmount is null) yield return new ValidationError(ErrorMessages.BudgetAmountRequired, nameof(fields.BudgetAmount));
        else if (BudgetValidation.ValidateAmount(fields.BudgetAmount.Value) is { } amountError) yield return amountError;
        if (ValidateSynopsis(fields.Synopsis) is { } synopsisError) yield return synopsisError;
    }
}
