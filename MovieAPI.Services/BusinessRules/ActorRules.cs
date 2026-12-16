using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce credit uniqueness, deletion restrictions and the final cast limit.</summary>
public static class ActorRules
{
    // BR-002 start
    // BR-002 notes: A repeated assignment can succeed without inserting another row.
    internal static ConflictError? CheckAssignment(IEnumerable<ActorDTO> cast, int actorId) =>
        cast.Any(actor => actor.Id == actorId) ? new ConflictError(ErrorMessages.ActorAlreadyAssigned) : null;

    internal static ConflictError? ValidateMembership(PendingChanges changes)
    {
        if (changes.StoredCredits.Any(changes.AddedCredits.Contains))
            return new ConflictError(ErrorMessages.ActorAlreadyAssigned);
        return null;
    }
    // BR-002 finish

    // BR-009 start
    internal static ConflictError? ValidateDeletion(Deletion actor)
    {
        if (actor.HasAddedLinks || actor.HasRemainingLinks)
            return new ActorInUseError(actor.Id);
        return null;
    }
    // BR-009 finish

    // BR-005 start
    public static ValidationError? ValidateCast(this BusinessRuleSettings settings, string genre, int storedCount, int change, bool ruleOrGenreChanged)
    {
        var limit = settings.MaxActorsPerDocumentary;
        if (!GenreRules.IsDocumentary(genre) || storedCount + change <= limit) return null;
        if (change > 0) return new ConflictError(ErrorMessages.GenreActorLimitReached(genre, limit));
        var message = ErrorMessages.DocumentaryActorLimitReached(limit);
        if (ruleOrGenreChanged) return new ConflictError(message);
        return new ValidationError(message, nameof(MovieMetadata.GenreId));
    }
    // BR-005 finish
}
