using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Changes;

namespace MovieAPI.Contracts.Validation;

/// <summary>Validate proposed values without looking up stored rows or reading business settings.</summary>
/// <remarks>The caller chooses how to handle errors from individual fields or a group of related fields.</remarks>
public interface IValidationService
{
    /// <summary>Check only the fields written in this save, before querying any related rows.</summary>
    IEnumerable<ValidationError> ValidateFields(ChangeFrontier changes);

    /// <summary>Check the resolved genre ID and any requested details before staging a movie. On success, writeDetails indicates whether to apply the detail fields.</summary>
    IReadOnlyList<ValidationError> ValidateMovieWrite(IMovieWrite movie, bool updateDetails, out bool writeDetails);
}
