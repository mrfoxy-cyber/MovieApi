namespace MovieAPI.ApiContracts.Movies.Responses;

public sealed record AgeOptionsResponse(int InitialMinimumAge, int MaximumAge, IReadOnlyDictionary<string, string> Countries);
