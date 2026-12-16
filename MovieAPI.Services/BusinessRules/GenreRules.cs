using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Resolve genre identity and protect genres that still have movies.</summary>
internal static class GenreRules
{
    internal static bool IsDocumentary(string? genre) =>
        string.Equals(genre, "Documentary", StringComparison.OrdinalIgnoreCase);

    // BR-010 start
    internal static void ValidateDeletion(Deletion genre)
    {
        if (genre.HasAddedLinks || genre.HasRemainingLinks)
            throw new BusinessRuleConflictException(ErrorMessages.GenreInUse);
    }
    // BR-010 finish

    // BR-011 start
    /// <summary>Report an unknown ID or name separately from a mismatched pair.</summary>
    /// <remarks>When both are supplied, the ID selects the row and a case-insensitive comparison checks the name. This catches stale combinations while accepting changes in capitalization.</remarks>
    internal static ServiceResult<MovieDTO>? ValidateGenre(MovieDTO request, GenreDTO? genre)
    {
        switch (genre)
        {
            case null when request.GenreId is int id:
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    ErrorMessages.GenreIdNotFound(id), nameof(request.GenreId));

            case null:
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    ErrorMessages.GenreNameNotFound(request.Genre), nameof(request.Genre));

            case GenreDTO found when request.GenreId.HasValue && !string.IsNullOrEmpty(request.Genre) &&
                !string.Equals(found.Name, request.Genre, StringComparison.OrdinalIgnoreCase):
                return ServiceResult<MovieDTO>.Failure(ServiceError.Validation,
                    ErrorMessages.GenreIdentityMismatch(found.Id, found.Name, request.Genre), nameof(request.Genre));

            default:
                return null;
        }
    }
    // BR-011 finish
}
