using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.Rules;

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
        const int max = MovieMetadata.MaxMinimumAge;
        if (movie.DefaultMinimumAge is < 0 or > max)
            return new($"Default age must be between 0 and {max}.", nameof(movie.DefaultMinimumAge));
        var seen = new HashSet<string>();
        foreach (var rule in movie.AgeOverrides)
        {
            if (string.IsNullOrEmpty(rule.CountryCode) || !MovieAgeRules.IsCountryCode(rule.CountryCode))
                return new("Choose a valid two-letter viewing country.", nameof(movie.AgeOverrides));
            if (!seen.Add(rule.CountryCode))
                return new($"Only one age is allowed for {rule.CountryCode}.", nameof(movie.AgeOverrides));
            if (rule.MinimumAge is < 0 or > max)
                return new($"Minimum age must be between 0 and {max}.", nameof(movie.AgeOverrides));
        }
        return null;
    }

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
