using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Validate the final state of one save and plan the review refresh before the transaction commits.</summary>
/// <remarks>All inputs are plain values. The same rules apply to service calls and standalone unit of work saves.</remarks>
public sealed class BusinessRuleValidator : IBusinessRuleValidator
{
    public bool RequiresBudgetCheck(string genre) => GenreRules.IsDocumentary(genre);

    public ReviewSchedule GetReviewSchedule(BusinessRuleSettings settings, bool scheduled) =>
        ReviewRules.GetSchedule(settings, scheduled);

    public int GetReviewLimit(BusinessRuleSettings settings, int releaseYear, int currentYear) =>
        settings.GetReviewLimit(releaseYear, currentYear);

    public ConflictError? ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives) =>
        ReviewRules.ValidateRefresh(plan, moviesWithNewArchives);

    public ReviewRefreshPlan PlanReviewRefresh(PendingChanges changes) => ReviewRules.Plan(changes);

    /// <summary>Return the first failure in the same order used for a save. The caller handles rollback and review planning.</summary>
    public ValidationError? Validate(PendingChanges changes)
    {
        foreach (var reference in changes.References)
            if (ValidateReference(reference) is { } missing) return missing;

        var conflict = MovieRules.ValidateTitles(changes)
            ?? MovieDetailsRules.ValidateOwnership(changes)
            ?? BudgetRules.ValidateOwnership(changes)
            ?? ActorRules.ValidateMembership(changes);
        if (conflict is not null) return conflict;

        foreach (var actor in changes.DeletedActors)
            if (ActorRules.ValidateDeletion(actor) is { } actorError) return actorError;
        foreach (var genre in changes.DeletedGenres)
            if (GenreRules.ValidateDeletion(genre) is { } genreError) return genreError;

        if (changes.WrittenAmounts.Count == 0 && changes.Casts.Count == 0 && changes.Budgets.Count == 0)
            return null;

        var settings = changes.Settings ?? throw new InvalidOperationException("Missing limits for the pending save.");
        foreach (var amount in changes.WrittenAmounts)
            if (settings.ValidateMinimumBudget(amount) is { } minimumError) return minimumError;
        foreach (var cast in changes.Casts)
        {
            var error = settings.ValidateCast(cast.Genre, cast.StoredCount, cast.Change, cast.RuleOrGenreChanged);
            if (error is not null) return error;
        }
        foreach (var budget in changes.Budgets)
        {
            var error = settings.ValidateGenreBudget(budget.Genre, budget.Amount, budget.Currency, budget.RuleOrLookupChanged);
            if (error is not null) return error;
        }
        return null;
    }

    // BR-011 start
    private static ValidationError? ValidateReference(ReferenceCheck reference)
    {
        if (reference.RequestedCount == reference.StoredCount) return null;
        var message = reference.Field switch
        {
            nameof(MovieMetadata.GenreId) => ErrorMessages.GenreNotFound,
            nameof(MovieDetails.LanguageId) => ErrorMessages.LanguageNotFound,
            nameof(MovieDetails.BudgetId) => ErrorMessages.BudgetNotFound,
            nameof(Budget.CurrencyId) => ErrorMessages.CurrencyNotFound,
            nameof(Review.ReviewerId) => ErrorMessages.ReviewerNotFound,
            "PersonId" => ErrorMessages.PersonNotFound,
            "ActorId" => ErrorMessages.ActorNotFound,
            nameof(Review.MovieId) => ErrorMessages.MovieNotFound,
            _ => throw new ArgumentOutOfRangeException(nameof(reference))
        };
        return new ValidationError(message, reference.Field);
    }
    // BR-011 finish
}
