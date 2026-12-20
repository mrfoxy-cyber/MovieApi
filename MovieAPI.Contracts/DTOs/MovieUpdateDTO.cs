using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.DTOs;

// PUT /movies/{id} replaces metadata. Details have their own PUT and DELETE.
public class MovieUpdateDTO
{
    [Required(ErrorMessage = ErrorMessages.MovieTitleRequired)]
    [MaxLength(MovieMetadata.MaxTitleLength, ErrorMessage = ErrorMessages.MovieTitleTooLong)]
    public string? Title { get => field; set => field = TextCleanup.Trim(value); }
    [Range(1, MovieMetadata.MaxYear)]
    public int Year { get; set; }
    [Range(1, int.MaxValue)]
    public int Duration { get; set; }
    [MaxLength(MovieMetadata.MaxCountryLength)]
    public string? Country { get => field; set => field = TextCleanup.Trim(value); }
    public int? DefaultMinimumAge { get; set; }
    public IReadOnlyList<Core.Rules.CountryAge>? AgeOverrides { get; set; }
    [Range(1, int.MaxValue)]
    public int? GenreId { get; set; }
    [MaxLength(TextLimits.GenreName)]
    public string? Genre { get => field; set => field = TextCleanup.Trim(value); }
}
