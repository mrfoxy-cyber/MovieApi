namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record DeleteMovieSnapshot(
    int Id, string Title, int Year, int DefaultMinimumAge, bool Deleting = false, string? Error = null);
