using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;

namespace MovieAPI.Data.Repositories;

/// <summary>Stop a rejected write before modifying tracked data or committing the transaction.</summary>
internal static class ValidationErrorExtensions
{
    /// <summary>Keep single-error responses stable. A batch with any conflict returns 409 with all messages.</summary>
    internal static void ThrowIfAny(this IEnumerable<ValidationError?> results)
    {
        var errors = results.OfType<ValidationError>().ToHashSet();
        if (errors.Count <= 1)
        {
            errors.SingleOrDefault().ThrowIfInvalid();
            return;
        }

        var messages = errors.ByField();
        var summary = string.Join(" ", messages.Values.SelectMany(group => group));
        if (errors.Any(error => error is ConflictError))
            throw new BusinessRuleConflictException(summary) { Errors = messages };

        throw new BusinessRuleValidationException(summary, messages.Keys.First()) { Errors = messages };
    }

    /// <summary>Translate a returned error to the existing write exception. A blocked actor deletion keeps its actor ID for the deletion result.</summary>
    internal static void ThrowIfInvalid(this ValidationError? error)
    {
        if (error is null) return;
        throw error switch
        {
            ActorInUseError actor => new ActorHasMoviesException(actor.ActorId),
            ConflictError conflict => new BusinessRuleConflictException(conflict.Message, field: conflict.Field),
            { Field: { } field } => new BusinessRuleValidationException(error.Message, field),
            _ => new InvalidOperationException("A write validation error must identify its field.")
        };
    }
}
