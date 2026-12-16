using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.Validation;

/// <summary>Check catalog names and the input needed to look up a genre.</summary>
internal static class GenreValidation
{
    /// <summary>Require a nonblank catalog name for both creation and renaming.</summary>
    internal static ValidationError? ValidateName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? new ValidationError(ErrorMessages.GenreNameRequired, nameof(Genre.Name)) : null;

    // BR-011 start
    /// <summary>A movie can identify its genre by ID alone. Without an ID it needs a name for lookup.</summary>
    internal static ValidationError? ValidateSelection(MovieDTO movie) =>
        movie.GenreId is null && string.IsNullOrWhiteSpace(movie.Genre)
            ? new ValidationError(ErrorMessages.GenreNameOrIdRequired, nameof(movie.Genre))
            : null;
    // BR-011 finish
}
