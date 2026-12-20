namespace MovieAPI.ApiContracts.Movies.Requests;

// PUT replaces only metadata. Duration is in seconds.
public sealed record UpdateMovieRequest(string Title, int Year, int Duration, int GenreId, string? Country,
    int? DefaultMinimumAge = null, IReadOnlyList<CountryAgeRating>? AgeOverrides = null);
