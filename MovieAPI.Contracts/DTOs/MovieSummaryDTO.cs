using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.DTOs;

// Movie list responses contain scalar details; collections belong to MovieDTO.
public class MovieSummaryDTO
{
    public int Id { get; set; }
    [Required(ErrorMessage = ErrorMessages.MovieTitleRequired)]
    [MaxLength(MovieMetadata.MaxTitleLength, ErrorMessage = ErrorMessages.MovieTitleTooLong)]
    public string Title { get => field; set => field = TextCleanup.Trim(value); } = "";
    [Range(1, MovieMetadata.MaxYear)]
    public int Year { get; set; }
    [Range(1, int.MaxValue)]
    public int Duration { get; set; }
    [MaxLength(MovieMetadata.MaxCountryLength)]
    public string? Country
    {
        get => field;
        set => field = string.IsNullOrWhiteSpace(value) ? null : TextCleanup.Trim(value);
    }
    [Range(1, int.MaxValue)]
    public int? GenreId { get; set; }
    [MaxLength(TextLimits.GenreName)]
    public string? Genre { get => field; set => field = value is null ? null : TextCleanup.Trim(value); }
    [MaxLength(TextLimits.Synopsis)]
    public string? Synopsis { get; set; }
    public int? LanguageId { get; set; }
    [MaxLength(TextLimits.LanguageName)]
    public string? Language { get; set; }
    public decimal? BudgetAmount { get; set; }
    public int? CurrencyId { get; set; }
    [MaxLength(TextLimits.CurrencyCode)]
    public string? Currency { get; set; }
}
