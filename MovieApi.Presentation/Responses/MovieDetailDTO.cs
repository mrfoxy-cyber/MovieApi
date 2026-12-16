using System.Text.Json.Serialization;
using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Presentation.Responses;

public sealed record MovieMetadataDTO(int Id, string Title, int Year, int Duration, string? Country,
    int? GenreId, string? Genre);

public sealed record MovieDetailsDTO(string Synopsis, int LanguageId, string? Language,
    decimal BudgetAmount, int CurrencyId, string? Currency);

public record MovieDetailDTO(MovieMetadataDTO Movie, MovieDetailsDTO? Details,
    List<ActorDTO> Actors, List<ReviewDTO> Reviews)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReviewLimitNotice { get; init; }

    public static MovieDetailDTO From(MovieDTO source) => new(
        new MovieMetadataDTO(source.Id, source.Title, source.Year, source.Duration, source.Country,
            source.GenreId, source.Genre),
        source.Synopsis is null ? null : new MovieDetailsDTO(source.Synopsis, source.LanguageId!.Value,
            source.Language, source.BudgetAmount!.Value, source.CurrencyId!.Value, source.Currency),
        source.Actors, source.Reviews)
    { ReviewLimitNotice = source.ReviewLimitNotice };
}
