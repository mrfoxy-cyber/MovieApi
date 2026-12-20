using System.Collections.Immutable;

namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record CountryAgeSnapshot(string CountryCode, int MinimumAge);

public sealed record ViewingCountrySnapshot(string Code, string Name);

public sealed record AgeOptionsSnapshot(int InitialMinimumAge, int MaximumAge,
    ImmutableArray<ViewingCountrySnapshot> Countries);

// Keep the preview separate from the values the editor can save.
public sealed record AgeRatingSnapshot(int DefaultMinimumAge, ImmutableArray<CountryAgeSnapshot> Overrides,
    int MinimumAge, string ViewingCountry)
{
    public string Label => $"{MinimumAge}+";
}
