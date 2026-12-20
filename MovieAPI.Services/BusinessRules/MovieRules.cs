using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.Rules;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Check title uniqueness and supported viewing countries.</summary>
internal static class MovieRules
{
    // BR-012 start
    internal static ValidationError? ValidateViewingCountry(string? code) =>
        !string.IsNullOrEmpty(code) && MovieAgeRules.IsCountryCode(code)
            ? null
            : new("Choose a valid two-letter viewing country.", nameof(MovieMetadata.AgeOverrides));
    // BR-012 finish

    // BR-001 start
    internal static ConflictError? ValidateTitles(RelationshipPlan changes, RelationshipFacts stored)
    {
        return stored.TitleExists || changes.Titles.HasDuplicates(t => t.Title, StringComparer.OrdinalIgnoreCase)
            ? new ConflictError(ErrorMessages.MovieTitleInUse, nameof(MovieMetadata.Title)) : null;
    }
    // BR-001 finish
}
