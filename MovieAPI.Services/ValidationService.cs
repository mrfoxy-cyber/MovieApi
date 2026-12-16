using System.ComponentModel.DataAnnotations;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

/// <summary>Checks application input annotations before staging writes.</summary>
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

    /// <summary>Keep the offending field alongside the message so the controller can associate a validation error with the input.</summary>
    internal static ServiceResult<MovieDTO> InvalidMovie(string message, string? field = null) =>
        ServiceResult<MovieDTO>.Failure(ServiceError.Validation, message, field);
}
