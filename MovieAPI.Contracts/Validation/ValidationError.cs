using MovieAPI.Core.Errors;

namespace MovieAPI.Contracts.Validation;

/// <summary>A failed check carries the original message and, when available, the affected field.</summary>
public record ValidationError(string Message, string? Field = null);

/// <summary>The proposed operation conflicts with the catalog or a configured limit.</summary>
public record ConflictError(string Message, string? Field = null) : ValidationError(Message, Field);

/// <summary>Keep the actor ID so a caller can distinguish a blocked deletion from other conflicts.</summary>
public sealed record ActorInUseError(int ActorId) : ConflictError(ErrorMessages.ActorHasMovies(ActorId), "ActorId");

/// <summary>Keep each field message once even when several rows fail the same check.</summary>
public static class ValidationErrors
{
    public static IReadOnlyDictionary<string, string[]> ByField(this IEnumerable<ValidationError> errors) =>
        errors.GroupBy(error => error.Field ?? string.Empty)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).Distinct().ToArray());
}
