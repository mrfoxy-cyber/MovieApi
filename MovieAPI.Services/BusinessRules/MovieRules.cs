using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce title uniqueness across pending edits and stored movies.</summary>
internal static class MovieRules
{
    internal static ConflictError? ValidateTitles(PendingChanges changes)
    {
        // BR-001 start
        if (changes.StoredTitleMatch || changes.Titles.Distinct(StringComparer.OrdinalIgnoreCase).Count() != changes.Titles.Length)
            return new ConflictError(ErrorMessages.MovieTitleInUse, nameof(MovieMetadata.Title));
        return null;
        // BR-001 finish
    }
}
