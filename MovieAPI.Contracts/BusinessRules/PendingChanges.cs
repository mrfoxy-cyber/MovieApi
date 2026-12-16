using System.Collections.Immutable;

namespace MovieAPI.Contracts.BusinessRules;

/// <summary>Only stored relationships that survive this save. Proposed values live in the change frontier.</summary>
public sealed record RelationshipFacts
{
    public bool TitleExists { get; init; }
    public bool CreditExists { get; init; }
    public bool MovieHasDetails { get; init; }
    public bool BudgetHasOwner { get; init; }
    public ImmutableArray<int> ActorsWithMovies { get; init; } = [];
    public ImmutableArray<int> GenresWithMovies { get; init; } = [];
}

public sealed record ReviewSchedule(bool RunNow, TimeSpan Interval);

public sealed class ReviewRefreshPlan
{
    public bool AllMovies { get; init; }
    public HashSet<int> MovieIds { get; } = [];
    public HashSet<int> ProtectedMovies { get; } = [];
    public bool RequiresRefresh => AllMovies || MovieIds.Count > 0;
}
