namespace MovieAPI.ApiContracts.Movies.Responses;

// Extra fields requested when a movie is opened.
public sealed record MovieDetailsResponse(
    string? Synopsis, string? Language, IReadOnlyList<MovieActorResponse> Actors,
    IReadOnlyList<MovieReviewResponse> Reviews);
