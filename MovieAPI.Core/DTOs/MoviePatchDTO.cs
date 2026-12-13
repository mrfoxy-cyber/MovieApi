namespace MovieAPI.Core.DTOs;

using System.ComponentModel.DataAnnotations;

public class MoviePatchDTO : IValidatableObject
{
    public required MovieUpdateDTO Movie { get; set; }
    public required MovieDetailsPatchFields Details { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // DataAnnotations validates one object at a time. Include both nested DTOs.
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(Movie, new ValidationContext(Movie), errors, validateAllProperties: true);
        Validator.TryValidateObject(Details, new ValidationContext(Details), errors, validateAllProperties: true);
        return errors;
    }
}

public class MovieDetailsPatchFields
{
    public string? Synopsis { get; set; }
    public int? LanguageId { get; set; }
    public decimal? BudgetAmount { get; set; }
    public int? CurrencyId { get; set; }
}
