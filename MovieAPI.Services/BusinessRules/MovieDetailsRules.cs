using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce at most one details record per movie.</summary>
internal static class MovieDetailsRules
{
    internal static ConflictError? ValidateOwnership(PendingChanges changes)
    {
        // BR-004 start
        if (changes.StoredMovieLink || changes.DetailMovieIds.Distinct().Count() != changes.DetailMovieIds.Length)
            return new ConflictError(ErrorMessages.MovieAlreadyHasDetails);
        return null;
        // BR-004 finish
    }
}
