namespace MovieAPI.Core.DTOs;

public class MoviePatchDTO
{
    public required MovieUpdateDTO Movie { get; set; }
    public required MovieDetailsPatchFields Details { get; set; }
}

public class MovieDetailsPatchFields
{
    public string? Synopsis { get; set; }
    public int? LanguageId { get; set; }
    public decimal? BudgetAmount { get; set; }
    public int? CurrencyId { get; set; }
}
