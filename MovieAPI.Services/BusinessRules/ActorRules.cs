using System.Collections.Immutable;
using System.Linq.Expressions;
using MovieAPI.Core.Changes;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.Rules;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce credit uniqueness, deletion restrictions and the final cast limit.</summary>
public static class ActorRules
{
    // BR-002 start
    internal static readonly RuleInput<ImmutableArray<Credit>> MembershipChecks =
        new(["BR-002"], f => f.AddedCredits.Where(c => c.MovieId > 0 && c.ActorId > 0).ToImmutableArray());

    // BR-002 notes: A repeated assignment can succeed without inserting another row.
    internal static ConflictError? CheckAssignment(bool alreadyAssigned) =>
        alreadyAssigned ? new ConflictError(ErrorMessages.ActorAlreadyAssigned, nameof(Credit.ActorId)) : null;
    // BR-002 finish

    // BR-009 start
    internal static readonly RuleInput<ImmutableHashSet<int>> DeletedActors =
        new(["BR-009"], f => f.Deleted.For<Actor>());

    internal static readonly RuleInput<ImmutableArray<Credit>> AddedCredits =
        new(["BR-009"], f => f.AddedCredits);

    internal static readonly RuleInput<ImmutableArray<Credit>> RemovedCredits =
        new(["BR-009"], f => f.RemovedCredits);

    internal static ConflictError? ValidateDeletion(int actorId, RelationshipPlan changes, RelationshipFacts stored)
    {
        if (changes.AddedCredits.Any(c => c.ActorId == actorId) || stored.ActorsWithMovies.Contains(actorId))
            return new ActorInUseError(actorId);
        return null;
    }
    // BR-009 finish

    // BR-005 start
    internal static readonly Expression<Func<MovieLimitFacts, bool>> ExceedsCastLimit =
        movie => movie.IsDocumentary && movie.CastSize > movie.MaxActors;

    private static readonly Func<MovieLimitFacts, bool> CastLimitExceeded = ExceedsCastLimit.Compile();

    internal static readonly RuleInput<bool> CastLimitChanged =
        new(["BR-005"], f => f.Settings.MaxActorsPerDocumentary.HasValue);

    internal static readonly RuleInput<ImmutableArray<int>> IncreasedCasts =
        new(["BR-005"], f => FindIncreasedCasts(f.AddedCredits, f.RemovedCredits));

    private static ImmutableArray<int> FindIncreasedCasts(ImmutableArray<Credit> added, ImmutableArray<Credit> removed)
    {
        if (added.IsEmpty) return [];
        var counts = new Dictionary<int, int>();
        foreach (var credit in added)
            counts[credit.MovieId] = counts.GetValueOrDefault(credit.MovieId) + 1;
        foreach (var credit in removed)
            if (counts.ContainsKey(credit.MovieId)) counts[credit.MovieId]--;
        return [.. counts.Where(pair => pair.Value > 0).Select(pair => pair.Key)];
    }

    public static ValidationError? ValidateCast(this BusinessRuleSettings settings, string genre, int castSize, bool castIncreased, bool ruleOrGenreChanged)
    {
        var limit = settings.MaxActorsPerDocumentary;
        var facts = new MovieLimitFacts
        {
            IsDocumentary = GenreRules.IsDocumentary(genre), CastSize = castSize, MaxActors = limit
        };
        if (!CastLimitExceeded(facts)) return null;
        if (castIncreased) return new ConflictError(ErrorMessages.GenreActorLimitReached(genre, limit), nameof(MovieMetadata.Actors));
        var message = ErrorMessages.DocumentaryActorLimitReached(limit);
        if (ruleOrGenreChanged) return new ConflictError(message, nameof(MovieMetadata.Actors));
        return new ValidationError(message, nameof(MovieMetadata.GenreId));
    }
    // BR-005 finish
}
