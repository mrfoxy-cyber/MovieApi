using System.Collections.Immutable;

namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record AddMovieSnapshot(
    ImmutableArray<GenreSnapshot> Genres,
    bool Saving = false,
    string? Error = null);
