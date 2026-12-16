namespace MovieAPI.Core.Errors;

/// <summary>The proposed write conflicts with existing data or a configured limit.</summary>
public class BusinessRuleConflictException(string message, Exception? innerException = null, string? field = null)
    : Exception(message, innerException)
{
    public string? Field { get; } = field;
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }
}

public sealed class ActorHasMoviesException(int actorId)
    : BusinessRuleConflictException(ErrorMessages.ActorHasMovies(actorId));
