namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record DeleteMovieSnapshot(
    int Id, string Title, int Year, bool Deleting = false, string? Error = null);
