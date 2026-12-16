using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;

namespace MovieAPI.Data.Repositories;

/// <summary>Stop a rejected write before modifying tracked data or committing the transaction.</summary>
internal static class ValidationErrorExtensions
{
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
