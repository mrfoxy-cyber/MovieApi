using System.ComponentModel.DataAnnotations;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

/// <summary>Checks input annotations and verifies that a supplied genre ID and name identify the same genre.</summary>
/// <remarks>
/// These checks use the proposed values and any genre the caller has already resolved. They can run
/// before a repository changes tracked entities. Rules that depend on other pending edits or concurrent
/// writers still run at save time, including for writes that bypass these service methods.
/// </remarks>
internal static class ValidationService
{
    /// <summary>Apply DTO annotations for direct service calls and for values assembled after a JSON Patch.</summary>
    /// <remarks>Each failed service result carries one message and field, so the first annotation failure is returned to the caller.</remarks>
    internal static ServiceResult<T>? ValidateInput<T>(object request)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);
        return errors.FirstOrDefault() is { } error
            ? ServiceResult<T>.Failure(ServiceError.Validation, error.ErrorMessage!, error.MemberNames.FirstOrDefault())
            : null;
    }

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

    /// <summary>Keep the offending field alongside the message so the controller can associate a validation error with the input.</summary>
    internal static ServiceResult<MovieDTO> InvalidMovie(string message, string? field = null) =>
        ServiceResult<MovieDTO>.Failure(ServiceError.Validation, message, field);
}
