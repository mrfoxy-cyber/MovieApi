using System.Text.Json.Serialization;
using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Presentation.Responses;

/// <summary>Flat v2 movie lookup with independently selectable details, cast and active reviews.</summary>
public sealed class MovieLookupResponse : MovieSummaryDTO
{
    internal bool WithDetails { get; init; }

    /// <summary>Only present when withActors=true. An empty array means the movie has no cast.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonPropertyOrder(1)]
    public List<ActorDTO>? Actors { get; init; }

    /// <summary>Included by default. An empty array means the movie has no active reviews.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonPropertyOrder(2)]
    public List<ReviewDTO>? Reviews { get; init; }

    public static MovieLookupResponse From(MovieDTO movie, bool withActors, bool withReviews, bool withDetails) => new()
    {
        WithDetails = withDetails,
        Id = movie.Id,
        Title = movie.Title,
        Year = movie.Year,
        Duration = movie.Duration,
        Country = movie.Country,
        GenreId = movie.GenreId,
        Genre = movie.Genre,
        Synopsis = movie.Synopsis,
        LanguageId = movie.LanguageId,
        Language = movie.Language,
        BudgetAmount = movie.BudgetAmount,
        CurrencyId = movie.CurrencyId,
        Currency = movie.Currency,
        Actors = withActors ? movie.Actors : null,
        Reviews = withReviews ? movie.Reviews : null
    };
}
