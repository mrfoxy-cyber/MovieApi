using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.DTOs;

public sealed class MovieDetailsUpdateDTO
{
    [Required(ErrorMessage = ErrorMessages.SynopsisRequired)]
    [MaxLength(TextLimits.Synopsis)]
    public required string Synopsis { get; set; }

    [Range(1, int.MaxValue)]
    public required int LanguageId { get; set; }

    public required decimal BudgetAmount { get; set; }

    [Range(1, int.MaxValue)]
    public required int CurrencyId { get; set; }
}
