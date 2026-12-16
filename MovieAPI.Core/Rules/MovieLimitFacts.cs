namespace MovieAPI.Core.Rules;

/// <summary>Scalar inputs shared by SQL projections and in-memory documentary checks.
/// A null measurement means that the rule does not apply to this row.</summary>
public readonly record struct MovieLimitFacts
{
    public required bool IsDocumentary { get; init; }
    public int? CastSize { get; init; }
    public decimal? Budget { get; init; }
    public int MaxActors { get; init; }
    public decimal MaxBudget { get; init; }
}
