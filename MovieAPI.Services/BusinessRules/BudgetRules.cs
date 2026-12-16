using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Check budget ownership, amount precision and configured limits.</summary>
public static class BudgetRules
{
    // BR-007 start
    internal static void ValidateOwnership(PendingChanges changes)
    {
        if (changes.StoredBudgetLink || changes.DetailBudgetIds.Distinct().Count() != changes.DetailBudgetIds.Length)
            throw new BusinessRuleConflictException(ErrorMessages.BudgetAlreadyAssigned);
    }
    // BR-007 finish

    // BR-006 start
    public static void ValidateGenreBudget(this BusinessRuleSettings settings, string genre, decimal amount, string currency, bool ruleOrLookupChanged)
    {
        var limit = settings.MaxDocumentaryBudget;
        if (!GenreRules.IsDocumentary(genre) || amount <= limit) return;
        var message = ErrorMessages.DocumentaryBudgetLimitExceeded(currency, limit);
        if (ruleOrLookupChanged) throw new BusinessRuleConflictException(message);
        throw new BusinessRuleValidationException(message, nameof(IMovieDetailFields.BudgetAmount));
    }
    // BR-006 finish

    // BR-008 start
    public static void ValidateMinimumBudget(this BusinessRuleSettings settings, decimal amount)
    {
        if (amount < settings.MinMovieBudget)
            throw new BusinessRuleValidationException(ErrorMessages.BudgetBelowMinimum(settings.MinMovieBudget),
                nameof(IMovieDetailFields.BudgetAmount));
    }
    // BR-008 finish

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
