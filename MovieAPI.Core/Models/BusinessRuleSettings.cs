namespace MovieAPI.Core.Models;

public sealed class BusinessRuleSettings
{
    public int Id { get; init; }
    public int MaxReviewsPerMovie { get; init; }
    public int MaxActorsPerDocumentary { get; init; }
    public decimal MaxDocumentaryBudget { get; init; }
    public decimal MinMovieBudget { get; init; }

    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-005']" />
    public int? GetCastLimit(string? genre) =>
        IsDocumentary(genre) ? MaxActorsPerDocumentary : null;

    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-006']" />
    public decimal? GetBudgetLimit(string? genre, string currency) =>
        IsDocumentary(genre) && currency.ToUpperInvariant() is "SEK" or "USD" or "EUR"
            ? MaxDocumentaryBudget : null;

    public static bool IsDocumentary(string? genre) =>
        string.Equals(genre, "Documentary", StringComparison.OrdinalIgnoreCase);
}
