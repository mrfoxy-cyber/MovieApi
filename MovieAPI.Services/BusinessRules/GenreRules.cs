using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Resolve movie genre references and protect genres that still have movies.</summary>
internal static class GenreRules
{
    internal static bool IsDocumentary(string? genre) =>
        string.Equals(genre, "Documentary", StringComparison.OrdinalIgnoreCase);

    // BR-010 start
    internal static ConflictError? ValidateDeletion(Deletion genre)
    {
        if (genre.HasAddedLinks || genre.HasRemainingLinks)
            return new ConflictError(ErrorMessages.GenreInUse);
        return null;
    }
    // BR-010 finish

    // BR-011 start
    /// <summary>Report an unknown ID or name separately from a mismatched pair.</summary>
    /// <remarks>When both are supplied, the ID selects the row and a case-insensitive comparison checks the name. This catches stale combinations while accepting changes in capitalization.</remarks>
    internal static ValidationError? ValidateGenre(MovieDTO request, GenreDTO? genre)
    {
        switch (genre)
        {
            case null when request.GenreId is int id:
                return new ValidationError(ErrorMessages.GenreIdNotFound(id), nameof(request.GenreId));

            case null:
                return new ValidationError(ErrorMessages.GenreNameNotFound(request.Genre), nameof(request.Genre));

            case GenreDTO found when request.GenreId.HasValue && !string.IsNullOrEmpty(request.Genre) &&
                !string.Equals(found.Name, request.Genre, StringComparison.OrdinalIgnoreCase):
                return new ValidationError(ErrorMessages.GenreIdentityMismatch(found.Id, found.Name, request.Genre), nameof(request.Genre));

            default:
                return null;
        }
    }
    // BR-011 finish
}
