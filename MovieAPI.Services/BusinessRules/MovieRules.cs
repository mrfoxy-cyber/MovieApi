using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Validate proposed movie fields and ownership of titles and details.</summary>
internal static class MovieRules
{
    internal static void Validate(PendingChanges changes)
    {
        // BR-001 start
        if (changes.StoredTitleMatch || changes.Titles.Distinct(StringComparer.OrdinalIgnoreCase).Count() != changes.Titles.Length)
            throw new BusinessRuleConflictException(ErrorMessages.MovieTitleInUse, field: nameof(MovieMetadata.Title));
        // BR-001 finish

        // BR-004 start
        if (changes.StoredMovieLink || changes.DetailMovieIds.Distinct().Count() != changes.DetailMovieIds.Length)
            throw new BusinessRuleConflictException(ErrorMessages.MovieAlreadyHasDetails);
        // BR-004 finish
    }

    public static bool ValidateWrite(IMovieWrite movie, bool updateDetails)
    {
        if (movie.GenreId is null)
            throw new BusinessRuleValidationException(ErrorMessages.GenreIdRequired, nameof(movie.GenreId));
        if (!updateDetails || !HasDetails(movie)) return false;
        if (ValidateDetails(movie) is { } error)
            throw new BusinessRuleValidationException(error.Message, error.Field);
        return true;
    }

    public static void ValidateTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new BusinessRuleValidationException(ErrorMessages.MovieTitleRequired, nameof(MovieMetadata.Title));
        if (title != title.Trim())
            throw new BusinessRuleValidationException(ErrorMessages.MovieTitleNotTrimmed, nameof(MovieMetadata.Title));
    }

    public static void ValidateYear(int year, bool creating)
    {
        var maxYear = creating ? MovieMetadata.MaxCreationYear : MovieMetadata.MaxYear;
        if (year < 1 || year > maxYear)
            throw new BusinessRuleValidationException(
                creating ? ErrorMessages.MovieCreationYearOutOfRange : ErrorMessages.MovieYearOutOfRange,
                nameof(MovieMetadata.Year));
    }

    public static void ValidateDuration(int seconds)
    {
        if (seconds < 1)
            throw new BusinessRuleValidationException(ErrorMessages.MovieDurationOutOfRange, nameof(MovieMetadata.Duration));
    }

    public static bool HasDetails(IMovieDetailFields fields) =>
        fields.Synopsis is not null || fields.LanguageId is not null ||
        fields.BudgetAmount is not null || fields.CurrencyId is not null;

    // A movie can have no details. Once requested, all four values are needed for staging.
    public static (string Field, string Message)? ValidateDetails(IMovieDetailFields fields)
    {
        if (fields.LanguageId is null) return (nameof(fields.LanguageId), ErrorMessages.LanguageIdRequired);
        if (fields.CurrencyId is null) return (nameof(fields.CurrencyId), ErrorMessages.CurrencyIdRequired);
        if (fields.BudgetAmount is null) return (nameof(fields.BudgetAmount), ErrorMessages.BudgetAmountRequired);
        if (string.IsNullOrWhiteSpace(fields.Synopsis)) return (nameof(fields.Synopsis), ErrorMessages.SynopsisRequired);

        var error = BudgetRules.BudgetAmountError(fields.BudgetAmount.Value);
        return error is null ? null : (nameof(fields.BudgetAmount), error);
    }
}
