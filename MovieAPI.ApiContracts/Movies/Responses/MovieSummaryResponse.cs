namespace MovieAPI.ApiContracts.Movies.Responses;

public sealed record MovieSummaryResponse(
    int Id,
    string Title,
    int Year,
    int Duration,
    string? Country,
    int? GenreId,
    string? Genre,
    string? PosterUrl = null
);
