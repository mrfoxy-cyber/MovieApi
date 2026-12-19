namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record MovieSnapshot(
    int Id,
    string Title,
    int Year,
    string Runtime,
    string Genre,
    string Country,
    string? PosterUrl,
    MovieDetailsSnapshot Details);
