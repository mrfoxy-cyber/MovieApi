namespace MovieAPI.ApiContracts.Movies.Requests;

public sealed record CreateMovieRequest(string Title, int Year, int Duration, int GenreId, string? Country,
    int? DefaultMinimumAge = null, IReadOnlyList<CountryAgeRating>? AgeOverrides = null);
