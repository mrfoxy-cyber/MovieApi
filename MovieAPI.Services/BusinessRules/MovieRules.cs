using System.Collections.Immutable;
using MovieAPI.Core.Changes;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce title uniqueness across pending edits and stored movies.</summary>
internal static class MovieRules
{
    // BR-001 start
    internal static readonly RuleInput<ImmutableArray<TitleEdit>> WrittenTitles =
        new(["BR-001"], f => f.Titles);

    internal static readonly RuleInput<ImmutableHashSet<int>> DeletedMovies =
        new(["BR-001", "BR-009", "BR-010"], f => f.Deleted.For<MovieMetadata>());

    internal static ConflictError? ValidateTitles(RelationshipPlan changes, RelationshipFacts stored)
    {
        return stored.TitleExists || changes.Titles.HasDuplicates(t => t.Title, StringComparer.OrdinalIgnoreCase)
            ? new ConflictError(ErrorMessages.MovieTitleInUse, nameof(MovieMetadata.Title)) : null;
    }
    // BR-001 finish
}
