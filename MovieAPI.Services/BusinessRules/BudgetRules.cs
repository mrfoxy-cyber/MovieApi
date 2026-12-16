using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Check budget ownership and configured limits.</summary>
public static class BudgetRules
{
    // BR-007 start
    internal static ConflictError? ValidateOwnership(PendingChanges changes)
    {
        if (changes.StoredBudgetLink || changes.DetailBudgetIds.Distinct().Count() != changes.DetailBudgetIds.Length)
            return new ConflictError(ErrorMessages.BudgetAlreadyAssigned);
        return null;
    }
    // BR-007 finish

    // BR-006 start
    public static ValidationError? ValidateGenreBudget(this BusinessRuleSettings settings, string genre, decimal amount, string currency, bool ruleOrLookupChanged)
    {
        var limit = settings.MaxDocumentaryBudget;
        if (!GenreRules.IsDocumentary(genre) || amount <= limit) return null;
        var message = ErrorMessages.DocumentaryBudgetLimitExceeded(currency, limit);
        if (ruleOrLookupChanged) return new ConflictError(message);
        return new ValidationError(message, nameof(IMovieDetailFields.BudgetAmount));
    }
    // BR-006 finish

    // BR-008 start
    public static ValidationError? ValidateMinimumBudget(this BusinessRuleSettings settings, decimal amount)
    {
        if (amount < settings.MinMovieBudget)
            return new ValidationError(ErrorMessages.BudgetBelowMinimum(settings.MinMovieBudget),
                nameof(IMovieDetailFields.BudgetAmount));
        return null;
    }
    // BR-008 finish
}
