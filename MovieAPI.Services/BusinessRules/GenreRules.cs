using System.Collections.Immutable;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Resolve movie genre references and protect genres that still have movies.</summary>
internal static class GenreRules
{
    internal static bool IsDocumentary(string? genre) =>
        string.Equals(genre, Genre.Documentary, StringComparison.OrdinalIgnoreCase);

    internal static ImmutableArray<int> FindChangedMovies(ImmutableArray<GenreEdit> genres, ImmutableHashSet<int> added) =>
        [.. genres.Where(g => !added.Contains(g.MovieId)).Select(g => g.MovieId)];

    internal static ImmutableArray<int> FindDocumentaryRenames(ImmutableArray<GenreRename> renames) =>
        [.. renames.Where(g => IsDocumentary(g.Name)).Select(g => g.GenreId)];

    // BR-010 start
    internal static ConflictError? ValidateDeletion(int genreId, RelationshipPlan changes, RelationshipFacts stored)
    {
        if (changes.Genres.Any(g => g.GenreId == genreId) || stored.GenresWithMovies.Contains(genreId))
            return new ConflictError(ErrorMessages.GenreInUse, "GenreId");
        return null;
    }
    // BR-010 finish

    // BR-011 start
    /// <summary>Report an unknown ID or name separately from a mismatched pair.</summary>
    /// <remarks>When both are supplied, the ID selects the row and a case-insensitive comparison checks the name. This catches stale combinations while accepting changes in capitalization.</remarks>
    internal static ValidationError? ValidateGenre(int? requestedId, string? requestedName, GenreDTO? resolved)
    {
        if (resolved is null)
            return requestedId is int id
                ? new ValidationError(ErrorMessages.GenreIdNotFound(id), nameof(MovieDTO.GenreId))
                : new ValidationError(ErrorMessages.GenreNameNotFound(requestedName), nameof(MovieDTO.Genre));
        if (requestedId.HasValue && !string.IsNullOrEmpty(requestedName) &&
            !string.Equals(resolved.Name, requestedName, StringComparison.OrdinalIgnoreCase))
            return new ValidationError(ErrorMessages.GenreIdentityMismatch(resolved.Id, resolved.Name, requestedName), nameof(MovieDTO.Genre));
        return null;
    }
    // BR-011 finish
}
