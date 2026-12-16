using System.Collections.Immutable;
using System.Linq.Expressions;
using MovieAPI.Core.Changes;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.Rules;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Check budget ownership and configured limits.</summary>
public static class BudgetRules
{
    // BR-007 start
    internal static ConflictError? ValidateOwnership(RelationshipPlan changes, RelationshipFacts stored)
    {
        return stored.BudgetHasOwner || changes.Details.HasDuplicates(d => d.BudgetId)
            ? new ConflictError(ErrorMessages.BudgetAlreadyAssigned, nameof(DetailLink.BudgetId)) : null;
    }
    // BR-007 finish

    // BR-006 start
    internal static readonly RuleInput<bool> BudgetLimitChanged =
        new(["BR-006"], f => f.Settings.MaxDocumentaryBudget.HasValue);

    internal static readonly RuleInput<ImmutableArray<int>> ChangedDetails =
        new(["BR-006"], f => f.Details.Select(d => d.DetailsId).ToImmutableArray());

    internal static readonly RuleInput<ImmutableArray<int>> ChangedBudgets =
        new(["BR-006"], f => f.Budgets.Select(b => b.BudgetId).ToImmutableArray());

    internal static readonly RuleInput<ImmutableArray<int>> RenamedCurrencies =
        new(["BR-006"], f => f.RenamedCurrencies);

    internal static readonly RuleInput<ImmutableHashSet<int>> AddedCurrencies =
        new(["BR-006"], f => f.Added.For<Currencies>());

    internal static readonly Expression<Func<MovieLimitFacts, bool>> ExceedsBudgetLimit =
        movie => movie.IsDocumentary && movie.Budget > movie.MaxBudget;

    private static readonly Func<MovieLimitFacts, bool> BudgetLimitExceeded = ExceedsBudgetLimit.Compile();

    public static ValidationError? ValidateGenreBudget(this BusinessRuleSettings settings, string genre, decimal amount, string currency, bool ruleOrLookupChanged)
    {
        var limit = settings.MaxDocumentaryBudget;
        var facts = new MovieLimitFacts
        {
            IsDocumentary = GenreRules.IsDocumentary(genre), Budget = amount, MaxBudget = limit
        };
        if (!BudgetLimitExceeded(facts)) return null;
        var message = ErrorMessages.DocumentaryBudgetLimitExceeded(currency, limit);
        if (ruleOrLookupChanged) return new ConflictError(message, nameof(IMovieDetailFields.BudgetAmount));
        return new ValidationError(message, nameof(IMovieDetailFields.BudgetAmount));
    }
    // BR-006 finish

    // BR-008 start
    internal static readonly RuleInput<ImmutableArray<decimal>> AmountsToCheck =
        new(["BR-008"], f => f.Budgets.Where(b => b.Amount.HasValue).Select(b => b.Amount!.Value).ToImmutableArray());

    internal static readonly RuleInput<decimal?> ProposedMinimum =
        new(["BR-008"], f => f.Settings.MinMovieBudget);

    public static ValidationError? ValidateMinimumBudget(decimal minimum, decimal amount)
    {
        if (amount < minimum)
            return new ValidationError(ErrorMessages.BudgetBelowMinimum(minimum),
                nameof(IMovieDetailFields.BudgetAmount));
        return null;
    }
    // BR-008 finish
}
