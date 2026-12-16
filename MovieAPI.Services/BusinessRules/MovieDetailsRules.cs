using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce at most one details record per movie.</summary>
internal static class MovieDetailsRules
{
    // BR-004 start
    internal static ConflictError? ValidateOwnership(RelationshipPlan changes, RelationshipFacts stored)
    {
        return stored.MovieHasDetails || changes.Details.HasDuplicates(d => d.MovieId)
            ? new ConflictError(ErrorMessages.MovieAlreadyHasDetails, nameof(DetailLink.MovieId)) : null;
    }
    // BR-004 finish
}
