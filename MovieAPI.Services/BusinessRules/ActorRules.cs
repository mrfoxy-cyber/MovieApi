using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Enforce credit uniqueness, deletion restrictions and the final cast limit.</summary>
public static class ActorRules
{
    // BR-002 start
    // BR-002 notes: A repeated assignment can succeed without inserting another row.
    internal static ServiceResult<bool>? CheckAssignment(IEnumerable<ActorDTO> cast, int actorId, bool allowExisting)
    {
        if (!cast.Any(actor => actor.Id == actorId)) return null;
        return allowExisting
            ? ServiceResult<bool>.Success(true)
            : ServiceResult<bool>.Failure(ServiceError.Conflict, ErrorMessages.ActorAlreadyAssigned);
    }

    internal static void ValidateMembership(PendingChanges changes)
    {
        if (changes.StoredCredits.Any(changes.AddedCredits.Contains))
            throw new BusinessRuleConflictException(ErrorMessages.ActorAlreadyAssigned);
    }
    // BR-002 finish

    // BR-009 start
    internal static void ValidateDeletion(Deletion actor)
    {
        if (actor.HasAddedLinks || actor.HasRemainingLinks)
            throw new ActorHasMoviesException(actor.Id);
    }
    // BR-009 finish

    // BR-005 start
    public static void ValidateCast(this BusinessRuleSettings settings, string genre, int storedCount, int change, bool ruleOrGenreChanged)
    {
        var limit = settings.MaxActorsPerDocumentary;
        if (!GenreRules.IsDocumentary(genre) || storedCount + change <= limit) return;
        if (change > 0) throw new BusinessRuleConflictException(ErrorMessages.GenreActorLimitReached(genre, limit));
        var message = ErrorMessages.DocumentaryActorLimitReached(limit);
        if (ruleOrGenreChanged) throw new BusinessRuleConflictException(message);
        throw new BusinessRuleValidationException(message, nameof(MovieMetadata.GenreId));
    }
    // BR-005 finish
}
