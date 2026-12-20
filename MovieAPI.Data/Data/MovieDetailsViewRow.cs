namespace MovieAPI.Data;

internal sealed class MovieDetailsViewRow
{
    public int MovieId { get; set; }
    public required string Title { get; set; }
    public int Year { get; set; }
    public int Duration { get; set; }
    public string? Country { get; set; }
    public string? PosterPath { get; set; }
    public int DefaultMinimumAge { get; set; }
    public int GenreId { get; set; }
    public required string GenreName { get; set; }
    public int? DetailsId { get; set; }
    public string? Synopsis { get; set; }
    public int? LanguageId { get; set; }
    public string? LanguageName { get; set; }
    public int? BudgetId { get; set; }
    public decimal? BudgetAmount { get; set; }
    public int? CurrencyId { get; set; }
    public string? CurrencyName { get; set; }
}
