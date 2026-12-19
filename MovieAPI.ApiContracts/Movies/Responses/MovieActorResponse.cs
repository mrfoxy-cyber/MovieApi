namespace MovieAPI.ApiContracts.Movies.Responses;

public sealed record MovieActorResponse(
    int Id, string? StageName, string Name, string LastName, DateTime? BirthDate);
