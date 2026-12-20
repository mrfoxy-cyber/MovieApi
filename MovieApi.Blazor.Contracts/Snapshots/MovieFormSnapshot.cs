using System.Collections.Immutable;

namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record MovieFormSnapshot(
    ImmutableArray<GenreSnapshot> Genres,
    AgeOptionsSnapshot AgeOptions,
    MovieSnapshot? Original = null,
    bool Saving = false,
    string? Error = null);
