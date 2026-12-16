namespace MovieAPI.Core.Models;

public sealed class BusinessRuleSettings : TimestampedEntity
{
    public int Id { get; init; }
    public int MaxReviewsPerMovie { get; init; }
    public int MaxReviewsPerOlderMovie { get; init; } = 5;
    public int MaxActorsPerDocumentary { get; init; }
    public decimal MaxDocumentaryBudget { get; init; }
    public decimal MinMovieBudget { get; init; }

    // We only store release years. Exactly 20 years old still uses the general limit.
    public int GetReviewLimit(int releaseYear, int currentYear) =>
        releaseYear < currentYear - 20
            ? Math.Min(MaxReviewsPerMovie, MaxReviewsPerOlderMovie)
            : MaxReviewsPerMovie;

    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-005']" />
    public int? GetCastLimit(string? genre) =>
        IsDocumentary(genre) ? MaxActorsPerDocumentary : null;

    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-006']" />
    public decimal? GetBudgetLimit(string? genre) =>
        IsDocumentary(genre) ? MaxDocumentaryBudget : null;

    public static bool IsDocumentary(string? genre) =>
        string.Equals(genre, "Documentary", StringComparison.OrdinalIgnoreCase);
}
