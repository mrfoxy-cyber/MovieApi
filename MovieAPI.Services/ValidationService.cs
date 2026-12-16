using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

internal static class ValidationService
{
    internal static ServiceResult<T>? ValidateInput<T>(object request)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);
        return errors.FirstOrDefault() is { } error
            ? ServiceResult<T>.Failure(ServiceError.Validation, error.ErrorMessage!, error.MemberNames.FirstOrDefault())
            : null;
    }

    // BR-011 start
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

    internal static ServiceResult<MovieDTO> InvalidMovie(string message, string? field = null) =>
        ServiceResult<MovieDTO>.Failure(ServiceError.Validation, message, field);
}
