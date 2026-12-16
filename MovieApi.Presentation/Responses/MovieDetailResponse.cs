using System.Text.Json.Serialization;
using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Presentation.Responses;

/// <summary>Movie identity, release information and genre in the nested v2 response.</summary>
public sealed record MovieMetadataResponse(int Id, string Title, int Year, int Duration, string? Country,
    int? GenreId, string? Genre);

/// <summary>Synopsis, language and budget for a movie with details.</summary>
public sealed record MovieDetailsSectionResponse(string Synopsis, int LanguageId, string? Language,
    decimal BudgetAmount, int CurrencyId, string? Currency);

/// <summary>The v2 details lookup and the shared part of a successful movie PATCH response.</summary>
public record MovieDetailResponse(MovieMetadataResponse Movie, MovieDetailsSectionResponse? Details,
    List<ActorDTO> Actors, List<ReviewDTO> Reviews)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReviewLimitNotice { get; init; }

    public static MovieDetailResponse From(MovieDTO source) => new(
        new MovieMetadataResponse(source.Id, source.Title, source.Year, source.Duration, source.Country,
            source.GenreId, source.Genre),
        source.Synopsis is null ? null : new MovieDetailsSectionResponse(source.Synopsis, source.LanguageId!.Value,
            source.Language, source.BudgetAmount!.Value, source.CurrencyId!.Value, source.Currency),
        source.Actors, source.Reviews)
    { ReviewLimitNotice = source.ReviewLimitNotice };
}
