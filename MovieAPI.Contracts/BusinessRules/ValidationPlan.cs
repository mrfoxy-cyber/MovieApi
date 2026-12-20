using System.Collections.Immutable;
using System.Linq.Expressions;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Rules;

namespace MovieAPI.Contracts.BusinessRules;

/// <summary>Facts requested by the business layer for one save. New rows still have temporary IDs.</summary>
public sealed record ValidationPlan(ChangeFrontier Changes)
{
    public required ImmutableArray<ReferenceEdit> References { get; init; }
    public required ImmutableArray<string?> ViewingCountries { get; init; }
    public required RelationshipPlan Relationships { get; init; }
    public required ImmutableArray<decimal> Amounts { get; init; }
    public required decimal? MinimumBudget { get; init; }
    public required ImmutableArray<ReviewEdit> Reviews { get; init; }
    public required ImmutableHashSet<int> AddedReviews { get; init; }
    public required ImmutableHashSet<int> DeletedReviews { get; init; }
    public required ImmutableArray<int> MoviesWithChangedYear { get; init; }
    public required bool RefreshAllReviews { get; init; }
    public required MovieLimitPlan Limits { get; init; }

    public bool CheckRelationships => !Relationships.Titles.IsEmpty || !Relationships.Details.IsEmpty ||
        !Relationships.AddedCredits.IsEmpty || !Relationships.DeletedActors.IsEmpty || !Relationships.DeletedGenres.IsEmpty;
    public bool CheckReviews => RefreshAllReviews || !MoviesWithChangedYear.IsEmpty || !Reviews.IsEmpty;
}

/// <summary>Both the stored lookups and conflict checks use these edits. Removals can free an existing title or link.</summary>
public sealed record RelationshipPlan
{
    public required ImmutableArray<TitleEdit> Titles { get; init; }
    public required ImmutableHashSet<int> DeletedMovies { get; init; }
    public required ImmutableArray<DetailLink> Details { get; init; }
    public required ImmutableHashSet<int> DeletedDetails { get; init; }
    public required ImmutableArray<Credit> Membership { get; init; }
    public required ImmutableArray<Credit> AddedCredits { get; init; }
    public required ImmutableArray<Credit> RemovedCredits { get; init; }
    public required ImmutableHashSet<int> DeletedActors { get; init; }
    public required ImmutableArray<GenreEdit> Genres { get; init; }
    public required ImmutableHashSet<int> DeletedGenres { get; init; }
}

/// <summary>Genre changes affect both limits. Cast and budget edits affect only their own rule.</summary>
public sealed record MovieLimitPlan
{
    public required Expression<Func<MovieLimitFacts, bool>> ExceedsCastLimit { get; init; }
    public required Expression<Func<MovieLimitFacts, bool>> ExceedsBudgetLimit { get; init; }
    public required bool AllCasts { get; init; }
    public required bool AllBudgets { get; init; }
    public required ImmutableArray<int> GenreIds { get; init; }
    public required ImmutableArray<int> MovieIds { get; init; }
    public required ImmutableArray<int> IncreasedCasts { get; init; }
    public required ImmutableArray<int> DetailsIds { get; init; }
    public required ImmutableArray<int> BudgetIds { get; init; }
    public required ImmutableArray<int> CurrencyIds { get; init; }
    public required ImmutableHashSet<int> AddedGenres { get; init; }
    public required ImmutableHashSet<int> AddedCurrencies { get; init; }

    private bool Both => !GenreIds.IsEmpty || !MovieIds.IsEmpty;
    public bool CheckCast => Both || AllCasts || !IncreasedCasts.IsEmpty;
    public bool CheckBudget => Both || AllBudgets || !DetailsIds.IsEmpty || !BudgetIds.IsEmpty || !CurrencyIds.IsEmpty;

    public IEnumerable<Expression<Func<MovieLimitFacts, bool>>> ActiveRules
    {
        get
        {
            if (CheckCast) yield return ExceedsCastLimit;
            if (CheckBudget) yield return ExceedsBudgetLimit;
        }
    }
}
