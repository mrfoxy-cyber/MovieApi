using System.ComponentModel.DataAnnotations;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.Validation;

/// <summary>Check request annotations and field values independently of other rows and configured policies.</summary>
/// <remarks>A failed check returns a ValidationError. The caller decides whether to return a service failure or stop a write. Data uses IValidationService to validate written fields even when a caller skips the HTTP request and application service.</remarks>
public sealed class ValidationService : IValidationService
{
    public ValidationError? ValidateMovieWrite(IMovieWrite movie, bool updateDetails, out bool writeDetails) =>
        MovieValidation.ValidateWrite(movie, updateDetails, out writeDetails);

    /// <summary>Reuse the written-field check before staging a genre creation or rename.</summary>
    internal static ValidationError? ValidateGenreName(string? name) => GenreValidation.ValidateName(name);

    /// <summary>Return the first annotation error for a direct service call or a movie assembled after PATCH.</summary>
    internal static ValidationError? ValidateInput(object request)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);
        return errors.FirstOrDefault() is { } error
            ? new ValidationError(error.ErrorMessage!, error.MemberNames.FirstOrDefault())
            : null;
    }

    public ValidationError? ValidateField(FieldWrite field) => field switch
    {
        TextLength text when text.Length <= text.Maximum => null,
        TextLength text => new ValidationError(text.Field == nameof(MovieMetadata.Title)
            ? string.Format(ErrorMessages.MovieTitleTooLong, text.Field, text.Maximum)
            : ErrorMessages.TextTooLong(text.Field, text.Maximum), text.Field),
        MovieTitle title => MovieValidation.ValidateTitle(title.Title),
        ReleaseYear year => MovieValidation.ValidateYear(year.Year, year.Creating),
        Duration duration => MovieValidation.ValidateDuration(duration.Seconds),
        RequiredText text => text.Field switch
        {
            TextField.Name => PersonValidation.ValidateName(text.Value),
            TextField.LastName => PersonValidation.ValidateLastName(text.Value),
            TextField.GenreName => GenreValidation.ValidateName(text.Value),
            TextField.Synopsis => MovieDetailsValidation.ValidateSynopsis(text.Value),
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        },
        BudgetAmount budget => BudgetValidation.ValidateAmount(budget.Amount),
        ReviewRating review => ReviewValidation.ValidateRating(review.Rating),
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };
}
