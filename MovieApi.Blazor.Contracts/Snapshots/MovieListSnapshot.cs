using System.Collections.Immutable;

namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record MovieListSnapshot(
    ImmutableArray<MovieSnapshot> Items,
    int TotalItems,
    int CurrentPage,
    int TotalPages);
