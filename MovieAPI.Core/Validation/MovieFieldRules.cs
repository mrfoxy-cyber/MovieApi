using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;

namespace MovieAPI.Core.Validation;

public static class MovieFieldRules
{
    public static bool HasDetails(MovieSummaryDTO fields) =>
        fields.Synopsis is not null || fields.LanguageId is not null ||
        fields.BudgetAmount is not null || fields.CurrencyId is not null;

    // A movie can have no details. Once requested, all four values are needed for staging.
    public static (string Field, string Message)? ValidateDetails(MovieSummaryDTO fields)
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
