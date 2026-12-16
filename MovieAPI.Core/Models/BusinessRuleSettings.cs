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
    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-005']" />
    public int MaxActorsPerDocumentary { get; init; }
    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-006']" />
    public decimal MaxDocumentaryBudget { get; init; }
    public decimal MinMovieBudget { get; init; }
}
