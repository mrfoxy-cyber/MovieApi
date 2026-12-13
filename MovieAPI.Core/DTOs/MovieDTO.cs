using System.ComponentModel.DataAnnotations;

namespace MovieAPI.Core.DTOs;

public class MovieDTO
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Please enter a movie title.")]
    public string Title { get => field; set => field = TextCleanup.Trim(value); } = "";
    [Range(1, 9999)]
    public int Year { get; set; }
    [Range(1, int.MaxValue)]
    public int Duration { get; set; }
    [Range(1, int.MaxValue)]
    public int? GenreId { get; set; }
    public string? Genre { get => field; set => field = value is null ? null : TextCleanup.Trim(value); }
    public string? Synopsis { get; set; }
    public int? LanguageId { get; set; }
    public string? Language { get; set; }
    public decimal? BudgetAmount { get; set; }
    public int? CurrencyId { get; set; }
    public string? Currency { get; set; }
    public List<ActorDTO> Actors { get; set; } = [];
    public List<ReviewDTO> Reviews { get; set; } = [];

    public MovieDTO Copy() => (MovieDTO)MemberwiseClone();
}
