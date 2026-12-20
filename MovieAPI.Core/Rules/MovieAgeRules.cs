using System.Globalization;
using System.Collections.Frozen;

namespace MovieAPI.Core.Rules;

public readonly record struct CountryAge
{
    public required string CountryCode { get; init; }
    public required int MinimumAge { get; init; }
}

public static class MovieAgeRules
{
    public static string Normalize(string? code) => code?.Trim().ToUpperInvariant() ?? "";

    // Both the editor and validation use the same set of regions supported by the host.
    public static FrozenDictionary<string, string> Countries { get; } = CultureInfo
        .GetCultures(CultureTypes.SpecificCultures)
        .Select(culture => new RegionInfo(culture.Name))
        .Where(region => region.TwoLetterISORegionName.Length == 2)
        .DistinctBy(region => region.TwoLetterISORegionName)
        .ToFrozenDictionary(region => region.TwoLetterISORegionName, region => region.EnglishName);

    public static bool IsCountryCode(string code) => Countries.ContainsKey(code);

    // BR-012 start
    public static int Resolve(int defaultMinimumAge, IEnumerable<CountryAge> overrides, string? viewingCountry)
    {
        var code = Normalize(viewingCountry);
        foreach (var rule in overrides)
            if (rule.CountryCode == code) return rule.MinimumAge;
        return defaultMinimumAge;
    }
    // BR-012 finish
}
