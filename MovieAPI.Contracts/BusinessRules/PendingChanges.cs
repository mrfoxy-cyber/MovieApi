using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.BusinessRules;

public sealed record ReferenceCheck(string Field, int RequestedCount, int StoredCount);
public sealed record Deletion(int Id, bool HasAddedLinks, bool HasRemainingLinks);
public sealed record CastSize(string Genre, int StoredCount, int Change, bool RuleOrGenreChanged);
public sealed record MovieBudget(string Genre, decimal Amount, string Currency, bool RuleOrLookupChanged);

// Null identifies an absent side of an insert or deletion. Temporary movie keys are resolved after saving.
public sealed record ReviewChange(int? PreviousMovieId, int? MovieId, bool WasArchived, bool IsArchived);

/// <summary>Facts about one write batch, including unchanged rows that can conflict with it.</summary>
public sealed class PendingChanges
{
    public List<ReferenceCheck> References { get; } = [];
    public string[] Titles { get; set; } = [];
    public bool StoredTitleMatch { get; set; }
    public int[] DetailMovieIds { get; set; } = [];
    public bool StoredMovieLink { get; set; }
    public int[] DetailBudgetIds { get; set; } = [];
    public bool StoredBudgetLink { get; set; }
    public HashSet<(int MovieId, int ActorId)> AddedCredits { get; } = [];
    public List<(int MovieId, int ActorId)> StoredCredits { get; } = [];
    public List<Deletion> DeletedActors { get; } = [];
    public List<Deletion> DeletedGenres { get; } = [];

    public BusinessRuleSettings? Settings { get; set; }
    public List<decimal> WrittenAmounts { get; } = [];
    public List<CastSize> Casts { get; } = [];
    public List<MovieBudget> Budgets { get; } = [];

    public bool ReviewLimitsChanged { get; set; }
    public List<int> MoviesWithChangedYear { get; } = [];
    public List<ReviewChange> Reviews { get; } = [];
}

public sealed record ReviewSchedule(bool RunNow, TimeSpan Interval);

public sealed class ReviewRefreshPlan
{
    public bool AllMovies { get; init; }
    public HashSet<int> MovieIds { get; } = [];
    public HashSet<int> ProtectedMovies { get; } = [];
    public bool RequiresRefresh => AllMovies || MovieIds.Count > 0;
}
