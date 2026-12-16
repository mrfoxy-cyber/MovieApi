using MovieAPI.Core.Errors;
using MovieAPI.Core.Validation;

namespace MovieAPI.Core.Models;

/// <include file="../Documentation/BusinessRules.xml" path="/businessRules/design" />
public sealed class BusinessRuleSettings : TimestampedEntity
{
    public const int DefaultReviewRefreshIntervalMinutes = 10;

    public int Id { get; init; }
    public int MaxReviewsPerMovie { get; init; }
    public int MaxReviewsPerOlderMovie { get; init; } = 5;
    public int OlderMovieAgeThreshold { get; init; } = 20;
    public int ReviewRefreshIntervalMinutes { get; init; } = DefaultReviewRefreshIntervalMinutes;
    public bool AutomaticReviewRefreshEnabled { get; init; } = true;
    public int MaxActorsPerDocumentary { get; init; }
    public decimal MaxDocumentaryBudget { get; init; }
    public decimal MinMovieBudget { get; init; }

    // BR-003 start
    // At exactly the configured age the general limit still applies.
    public int GetReviewLimit(int releaseYear, int currentYear) =>
        releaseYear < currentYear - OlderMovieAgeThreshold
            ? MaxReviewsPerOlderMovie
            : MaxReviewsPerMovie;
    // BR-003 finish

    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-005']" />
    public int? GetCastLimit(string? genre) =>
        IsDocumentary(genre) ? MaxActorsPerDocumentary : null;

    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-006']" />
    public decimal? GetBudgetLimit(string? genre) =>
        IsDocumentary(genre) ? MaxDocumentaryBudget : null;

    // BR-005 start
    public void ValidateCast(string genre, int storedCount, int change, bool ruleOrGenreChanged)
    {
        if (GetCastLimit(genre) is not int limit || storedCount + change <= limit) return;
        if (change > 0) throw new BusinessRuleConflictException(ErrorMessages.GenreActorLimitReached(genre, limit));
        var message = ErrorMessages.DocumentaryActorLimitReached(limit);
        if (ruleOrGenreChanged) throw new BusinessRuleConflictException(message);
        throw new BusinessRuleValidationException(message, nameof(MovieMetadata.GenreId));
    }
    // BR-005 finish

    // BR-006 start
    public void ValidateGenreBudget(string genre, decimal amount, string currency, bool ruleOrLookupChanged)
    {
        if (GetBudgetLimit(genre) is not decimal limit || amount <= limit) return;
        var message = ErrorMessages.DocumentaryBudgetLimitExceeded(currency, limit);
        if (ruleOrLookupChanged) throw new BusinessRuleConflictException(message);
        throw new BusinessRuleValidationException(message, nameof(IMovieDetailFields.BudgetAmount));
    }
    // BR-006 finish

    // BR-008 start
    public void ValidateMinimumBudget(decimal amount)
    {
        if (amount < MinMovieBudget)
            throw new BusinessRuleValidationException(ErrorMessages.BudgetBelowMinimum(MinMovieBudget),
                nameof(IMovieDetailFields.BudgetAmount));
    }
    // BR-008 finish

    public static bool IsDocumentary(string? genre) =>
        string.Equals(genre, "Documentary", StringComparison.OrdinalIgnoreCase);
}
