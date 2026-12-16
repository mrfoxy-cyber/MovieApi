using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce title uniqueness across pending edits and stored movies.</summary>
internal static class MovieRules
{
    // BR-001 start
    internal static ConflictError? ValidateTitles(RelationshipPlan changes, RelationshipFacts stored)
    {
        return stored.TitleExists || changes.Titles.HasDuplicates(t => t.Title, StringComparer.OrdinalIgnoreCase)
            ? new ConflictError(ErrorMessages.MovieTitleInUse, nameof(MovieMetadata.Title)) : null;
    }
    // BR-001 finish
}
