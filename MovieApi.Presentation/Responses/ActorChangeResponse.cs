namespace MovieAPI.Presentation.Responses;

/// <summary>Confirmation of an actor update or deletion, including the affected actor ID.</summary>
public sealed record ActorChangeResponse(string Message, int ActorId);
