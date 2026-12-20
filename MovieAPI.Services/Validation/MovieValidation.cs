using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Services.BusinessRules;

namespace MovieAPI.Services.Validation;

/// <summary>Validate movie fields, including the different release year ranges for inserts and edits.</summary>
internal static class MovieValidation
{
    internal static IReadOnlyList<ValidationError> ValidateWrite(IMovieWrite movie, bool updateDetails, out bool writeDetails)
    {
        var errors = new List<ValidationError>();
        if (ValidateAges(movie) is { } ageError) errors.Add(ageError);
        if (movie.GenreId is null)
            errors.Add(new ValidationError(ErrorMessages.GenreIdRequired, nameof(movie.GenreId)));
        var requested = updateDetails && MovieDetailsValidation.HasDetails(movie);
        if (requested) errors.AddRange(MovieDetailsValidation.ValidateDetails(movie));
        writeDetails = requested && errors.Count == 0;
        return errors;
    }

    internal static ValidationError? ValidateAges(IMovieWrite movie)
    {
        if (ValidateDefaultAge(movie.DefaultMinimumAge) is { } defaultError) return defaultError;
        var seen = new HashSet<string>();
        foreach (var rule in movie.AgeOverrides)
        {
            if (MovieRules.ValidateViewingCountry(rule.CountryCode) is { } countryError) return countryError;
            if (!seen.Add(rule.CountryCode))
                return new($"Only one age is allowed for {rule.CountryCode}.", nameof(movie.AgeOverrides));
            if (ValidateOverrideAge(rule.MinimumAge) is { } ageError) return ageError;
        }
        return null;
    }

    internal static ValidationError? ValidateDefaultAge(int age) =>
        age is < 0 or > MovieMetadata.MaxMinimumAge
            ? new($"Default age must be between 0 and {MovieMetadata.MaxMinimumAge}.", nameof(MovieMetadata.DefaultMinimumAge))
            : null;

    internal static ValidationError? ValidateOverrideAge(int age) =>
        age is < 0 or > MovieMetadata.MaxMinimumAge
            ? new($"Minimum age must be between 0 and {MovieMetadata.MaxMinimumAge}.", nameof(MovieMetadata.AgeOverrides))
            : null;

    internal static ValidationError? ValidateTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return new ValidationError(ErrorMessages.MovieTitleRequired, nameof(MovieMetadata.Title));
        return title != title.Trim()
            ? new ValidationError(ErrorMessages.MovieTitleNotTrimmed, nameof(MovieMetadata.Title))
            : null;
    }

    internal static ValidationError? ValidateYear(int year, bool creating)
    {
        var maxYear = creating ? MovieMetadata.MaxCreationYear : MovieMetadata.MaxYear;
        if (year >= 1 && year <= maxYear) return null;
        var message = creating ? ErrorMessages.MovieCreationYearOutOfRange : ErrorMessages.MovieYearOutOfRange;
        return new ValidationError(message, nameof(MovieMetadata.Year));
    }

    internal static ValidationError? ValidateDuration(int seconds) =>
        seconds < 1 ? new ValidationError(ErrorMessages.MovieDurationOutOfRange, nameof(MovieMetadata.Duration)) : null;
}
