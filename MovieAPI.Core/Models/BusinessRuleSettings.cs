namespace MovieAPI.Core.Models;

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

    public static bool IsDocumentary(string? genre) =>
        string.Equals(genre, "Documentary", StringComparison.OrdinalIgnoreCase);
}
