namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record SelectedMovieSnapshot(MovieSnapshot Movie, MovieDetailsStyle Style);

public enum MovieDetailsStyle { Full, Compact }
