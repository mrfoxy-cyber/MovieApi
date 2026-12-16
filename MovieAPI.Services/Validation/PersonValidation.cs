using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.Validation;

/// <summary>Check the individual name fields shared by people and their actor records.</summary>
internal static class PersonValidation
{
    internal static ValidationError? ValidateName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? new ValidationError(ErrorMessages.NameRequired, nameof(Person.Name)) : null;

    internal static ValidationError? ValidateLastName(string? lastName) =>
        string.IsNullOrWhiteSpace(lastName) ? new ValidationError(ErrorMessages.LastNameRequired, nameof(Person.LastName)) : null;
}
