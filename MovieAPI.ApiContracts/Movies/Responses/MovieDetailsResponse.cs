namespace MovieAPI.ApiContracts.Movies.Responses;

// The v2 list returns these fields together when details, cast and reviews are enabled.
public sealed record MovieDetailsResponse(
    int Id, string Title, int Year, int Duration, string? Country, string? Genre, string? PosterUrl,
    string? Synopsis, string? Language, IReadOnlyList<MovieActorResponse> Actors,
    IReadOnlyList<MovieReviewResponse> Reviews, int? GenreId = null,
    int? DefaultMinimumAge = null, IReadOnlyList<CountryAgeRating>? AgeOverrides = null, int? MinimumAge = null);
