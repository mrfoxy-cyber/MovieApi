using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Core.Validation;

public interface IMovieDetailFields
{
    string? Synopsis { get; }
    int? LanguageId { get; }
    decimal? BudgetAmount { get; }
    int? CurrencyId { get; }
}

public static class MovieFieldRules
{
    public static void ValidateTitle(string title)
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

        var error = BudgetAmountError(fields.BudgetAmount.Value);
        return error is null ? null : (nameof(fields.BudgetAmount), error);
    }

    // BR-008 start
    public static string? BudgetAmountError(decimal amount) => amount switch
    {
        < 0 => ErrorMessages.BudgetAmountNegative,
        > 99_999_999_999_999.9999m => ErrorMessages.BudgetAmountTooLarge,
        _ when decimal.Round(amount, 4) != amount => ErrorMessages.BudgetAmountTooPrecise,
        _ => null
    };
    // BR-008 finish
}
