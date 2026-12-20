namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record MovieSnapshot(
    int Id,
    string Title,
    int Year,
    string Runtime,
    string Genre,
    string Country,
    string? PosterUrl,
    MovieDetailsSnapshot Details,
    // Keep lossless inputs alongside the formatted runtime and country.
    int DurationSeconds,
    int? GenreId,
    string? CountryValue,
    AgeRatingSnapshot Rating);
