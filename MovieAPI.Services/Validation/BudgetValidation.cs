using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services.Validation;

/// <summary>Check that an amount is nonnegative and fits the stored precision and scale.</summary>
internal static class BudgetValidation
{
    // BR-008 start
    internal static ValidationError? ValidateAmount(decimal amount) => amount switch
    {
        < 0 => new ValidationError(ErrorMessages.BudgetAmountNegative, nameof(IMovieDetailFields.BudgetAmount)),
        > 99_999_999_999_999.9999m => new ValidationError(ErrorMessages.BudgetAmountTooLarge, nameof(IMovieDetailFields.BudgetAmount)),
        _ when decimal.Round(amount, 4) != amount => new ValidationError(ErrorMessages.BudgetAmountTooPrecise, nameof(IMovieDetailFields.BudgetAmount)),
        _ => null
    };
    // BR-008 finish
}
