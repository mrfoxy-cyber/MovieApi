using System.Collections.Immutable;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce at most one details record per movie.</summary>
internal static class MovieDetailsRules
{
    // BR-004 start
    internal static readonly RuleInput<ImmutableArray<DetailLink>> OwnershipLinks =
        new(["BR-004", "BR-007"], f => f.Details);

    internal static readonly RuleInput<ImmutableHashSet<int>> DeletedDetails =
        new(["BR-004", "BR-007"], f => f.Deleted.For<MovieDetails>());

    internal static ConflictError? ValidateOwnership(RelationshipPlan changes, RelationshipFacts stored)
    {
        return stored.MovieHasDetails || changes.Details.HasDuplicates(d => d.MovieId)
            ? new ConflictError(ErrorMessages.MovieAlreadyHasDetails, nameof(DetailLink.MovieId)) : null;
    }
    // BR-004 finish
}
