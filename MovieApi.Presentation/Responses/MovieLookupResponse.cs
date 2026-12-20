using System.Text.Json.Serialization;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.ApiContracts.Movies;

namespace MovieAPI.Presentation.Responses;

/// <summary>Flat v2 movie lookup with independently selectable details, cast and active reviews.</summary>
public sealed class MovieLookupResponse(MovieSummaryResponse summary)
{
    // Keep the summary fields at the top level of the existing V2 JSON.
    public int Id => summary.Id;
    public string Title => summary.Title;
    public int Year => summary.Year;
    public int Duration => summary.Duration;
    public string? Country => summary.Country;
    public int? GenreId => summary.GenreId;
    public string? Genre => summary.Genre;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PosterUrl => summary.PosterUrl;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DefaultMinimumAge { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CountryAgeRating>? AgeOverrides { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MinimumAge { get; init; }

    internal bool WithDetails { get; init; }
    public string? Synopsis { get; init; }
    public int? LanguageId { get; init; }
    public string? Language { get; init; }
    public decimal? BudgetAmount { get; init; }
    public int? CurrencyId { get; init; }
    public string? Currency { get; init; }

    /// <summary>Only present when withActors=true. An empty array means the movie has no cast.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonPropertyOrder(1)]
    public IReadOnlyList<MovieActorResponse>? Actors { get; init; }

    /// <summary>Included by default. An empty array means the movie has no active reviews.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonPropertyOrder(2)]
    public IReadOnlyList<MovieReviewResponse>? Reviews { get; init; }
}
