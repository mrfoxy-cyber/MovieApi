namespace MovieAPI.Core.DTOs;

// Movie list responses contain scalar details; collections belong to MovieDTO.
public class MovieSummaryDTO
{
    public int Id { get; set; }
    public string Title { get => field; set => field = TextCleanup.Trim(value); } = "";
    public int Year { get; set; }
    public int Duration { get; set; }
    public string? Country
    {
        get => field;
        set => field = string.IsNullOrWhiteSpace(value) ? null : TextCleanup.Trim(value);
    }
    public int? GenreId { get; set; }
    public string? Genre { get => field; set => field = value is null ? null : TextCleanup.Trim(value); }
    public string? Synopsis { get; set; }
    public int? LanguageId { get; set; }
    public string? Language { get; set; }
    public decimal? BudgetAmount { get; set; }
    public int? CurrencyId { get; set; }
    public string? Currency { get; set; }
}
