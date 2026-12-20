using System.Collections.Immutable;
using MovieAPI.Core.Models;

namespace MovieAPI.Core.Changes;

/// <summary>The fields written in one save, before any database lookups.
/// Typed collections carry the extra facts that validation and reconciliation need.
/// New rows can have temporary IDs until the transaction writes them.</summary>
public sealed record ChangeFrontier
{
    public EntityIds Added { get; init; } = EntityIds.Empty;
    public EntityIds Deleted { get; init; } = EntityIds.Empty;
    public ImmutableArray<FieldWrite> WrittenFields { get; init; } = [];
    public ImmutableArray<RequiredText> RequiredTexts { get; init; } = [];
    public ImmutableArray<TextLength> TextLengths { get; init; } = [];
    public ImmutableArray<int> Durations { get; init; } = [];
    public ImmutableArray<int> DefaultMinimumAges { get; init; } = [];
    public ImmutableArray<int> OverrideMinimumAges { get; init; } = [];
    public ImmutableArray<string?> ViewingCountries { get; init; } = [];
    public ImmutableArray<Rating> Ratings { get; init; } = [];
    public ImmutableArray<ReferenceEdit> References { get; init; } = [];
    public ImmutableArray<TitleEdit> Titles { get; init; } = [];
    public ImmutableArray<GenreEdit> Genres { get; init; } = [];
    public ImmutableArray<YearEdit> ReleaseYears { get; init; } = [];
    public ImmutableArray<DetailLink> Details { get; init; } = [];
    public ImmutableArray<BudgetEdit> Budgets { get; init; } = [];
    public ImmutableArray<Credit> AddedCredits { get; init; } = [];
    public ImmutableArray<Credit> RemovedCredits { get; init; } = [];
    public ImmutableArray<ReviewEdit> Reviews { get; init; } = [];

    public ImmutableArray<GenreRename> RenamedGenres { get; init; } = [];
    public ImmutableArray<int> RenamedCurrencies { get; init; } = [];
    public SettingEdits Settings { get; init; }
}

public static class ChangeQueries
{
    /// <summary>Compare written values only. A null key represents an omitted column on a partial edit.</summary>
    public static bool HasDuplicates<T, TKey>(this ImmutableArray<T> edits, Func<T, TKey> key,
        IEqualityComparer<TKey>? comparer = null)
    {
        if (edits.Length < 2) return false;
        var seen = new HashSet<TKey>(comparer);
        foreach (var edit in edits)
            if (key(edit) is { } value && !seen.Add(value)) return true;
        return false;
    }
}

/// <summary>Keys are local to an entity type. A movie and a budget can share the same numeric ID.</summary>
public sealed class EntityIds
{
    public static EntityIds Empty { get; } = new([]);
    private readonly ImmutableDictionary<Type, ImmutableHashSet<int>> ids;

    public EntityIds(IEnumerable<(Type Entity, int Id)> keys) =>
        ids = keys.GroupBy(key => key.Entity).ToImmutableDictionary(g => g.Key, g => g.Select(k => k.Id).ToImmutableHashSet());

    public ImmutableHashSet<int> For<T>() => ids.GetValueOrDefault(typeof(T), ImmutableHashSet<int>.Empty);
    public bool Contains(Type entity, int id) => ids.TryGetValue(entity, out var keys) && keys.Contains(id);
}

/// <summary>One non-key field written on insert or update. An omitted field has no entry.
/// Entity and Field reuse the type and property name from the model. No entity or value is retained.</summary>
public readonly record struct FieldWrite(Type Entity, int Id, string Field, bool IsNull);

public enum TextField { Name, LastName, GenreName, Synopsis }
public readonly record struct RequiredText(TextField Field, bool IsBlank)
{
    public RequiredText(TextField field, string? value) : this(field, string.IsNullOrWhiteSpace(value)) { }
}
public readonly record struct TextLength(string Field, int Length, int Maximum);
public readonly record struct ReferenceEdit(string Field, int Id, bool Deleted);
public readonly record struct TitleEdit(int MovieId, string Title);
public readonly record struct GenreEdit(int MovieId, int GenreId);
public readonly record struct YearEdit(int MovieId, int Year);
public readonly record struct GenreRename(int GenreId, string Name);
public readonly record struct Credit(int MovieId, int ActorId);

// Null means that this particular column was not written. Never infer a stored value from a detached entity.
public readonly record struct DetailLink(int DetailsId, int? MovieId, int? BudgetId);
public readonly record struct BudgetEdit(int BudgetId, decimal? Amount, int? CurrencyId);
public readonly record struct ReviewEdit(int ReviewId, int? MovieId, bool? Archived, bool CreationTimeChanged);
public readonly record struct SettingEdits(
    int? MaxActorsPerDocumentary = null,
    decimal? MaxDocumentaryBudget = null,
    decimal? MinMovieBudget = null,
    int? MaxReviewsPerMovie = null,
    int? MaxReviewsPerOlderMovie = null,
    int? OlderMovieAgeThreshold = null);
