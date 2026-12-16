using MovieAPI.Contracts.Repositories;

namespace MovieAPI.Contracts.Validation;

/// <summary>Validate proposed values without looking up stored rows or reading business settings.</summary>
/// <remarks>Each check returns the first error or null on success. The caller chooses how to handle it.</remarks>
public interface IValidationService
{
    /// <summary>Check one written field, including a field supplied by a partial update.</summary>
    ValidationError? ValidateField(FieldWrite field);

    /// <summary>Check the resolved genre ID and any requested details before staging a movie. On success, writeDetails indicates whether to apply the detail fields.</summary>
    ValidationError? ValidateMovieWrite(IMovieWrite movie, bool updateDetails, out bool writeDetails);
}
