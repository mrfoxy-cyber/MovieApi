using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.Validation;

/// <summary>Accept only defined ratings, regardless of the active review limit.</summary>
internal static class ReviewValidation
{
    internal static ValidationError? ValidateRating(Rating rating) =>
        Enum.IsDefined(rating) ? null : new ValidationError(ErrorMessages.RatingOutOfRange, nameof(Review.Rating));
}
