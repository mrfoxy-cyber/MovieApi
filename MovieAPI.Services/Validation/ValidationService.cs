using System.ComponentModel.DataAnnotations;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.Validation;

/// <summary>Check request annotations and field values independently of other rows and configured policies.</summary>
/// <remarks>A failed check returns a ValidationError. The caller decides whether to return a service failure or stop a write. Data uses IValidationService to validate written fields even when a caller skips the HTTP request and application service.</remarks>
public sealed class ValidationService : IValidationService
{
    public IReadOnlyList<ValidationError> ValidateMovieWrite(IMovieWrite movie, bool updateDetails, out bool writeDetails) =>
        MovieValidation.ValidateWrite(movie, updateDetails, out writeDetails);

    /// <summary>Reuse the written-field check before staging a genre creation or rename.</summary>
    internal static ValidationError? ValidateGenreName(string? name) =>
        GenreValidation.ValidateName(string.IsNullOrWhiteSpace(name));

    /// <summary>Collect annotation errors for a direct service call or a movie assembled after PATCH.</summary>
    internal static List<ValidationError> ValidateInput(object request)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);
        return errors.Select(error => new ValidationError(error.ErrorMessage!, error.MemberNames.FirstOrDefault())).ToList();
    }

    public IEnumerable<ValidationError> ValidateFields(ChangeFrontier changes)
    {
        foreach (var text in changes.TextLengths)
            if (text.Length > text.Maximum)
                yield return new ValidationError(text.Field == nameof(MovieMetadata.Title)
                    ? string.Format(ErrorMessages.MovieTitleTooLong, text.Field, text.Maximum)
                    : ErrorMessages.TextTooLong(text.Field, text.Maximum), text.Field);
        foreach (var text in changes.RequiredTexts)
            if (ValidateText(text) is { } error) yield return error;
        foreach (var title in changes.Titles)
            if (MovieValidation.ValidateTitle(title.Title) is { } error) yield return error;
        var added = changes.Added.For<MovieMetadata>();
        foreach (var year in changes.ReleaseYears)
            if (MovieValidation.ValidateYear(year.Year, added.Contains(year.MovieId)) is { } error) yield return error;
        foreach (var duration in changes.Durations)
            if (MovieValidation.ValidateDuration(duration) is { } error) yield return error;
        foreach (var age in changes.DefaultMinimumAges)
            if (MovieValidation.ValidateDefaultAge(age) is { } error) yield return error;
        foreach (var age in changes.OverrideMinimumAges)
            if (MovieValidation.ValidateOverrideAge(age) is { } error) yield return error;
        foreach (var budget in changes.Budgets)
            if (budget.Amount is decimal amount && BudgetValidation.ValidateAmount(amount) is { } error) yield return error;
        foreach (var rating in changes.Ratings)
            if (ReviewValidation.ValidateRating(rating) is { } error) yield return error;
    }

    private static ValidationError? ValidateText(RequiredText text) => text.Field switch
    {
        TextField.Name => PersonValidation.ValidateName(text.IsBlank),
        TextField.LastName => PersonValidation.ValidateLastName(text.IsBlank),
        TextField.GenreName => GenreValidation.ValidateName(text.IsBlank),
        TextField.Synopsis => MovieDetailsValidation.ValidateSynopsis(text.IsBlank),
        _ => throw new ArgumentOutOfRangeException(nameof(text))
    };
}
