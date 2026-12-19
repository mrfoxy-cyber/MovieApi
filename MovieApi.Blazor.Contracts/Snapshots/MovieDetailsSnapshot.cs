using System.Collections.Immutable;

namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record MovieDetailsSnapshot(
    string Synopsis,
    string Language,
    string Cast,
    ImmutableArray<ReviewSnapshot> Reviews);

public sealed record ReviewSnapshot(string ReviewerName, int Rating, string Comment);
