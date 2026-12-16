using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.DTOs;

public sealed class GenreUpdateDTO
{
    [Required]
    [MaxLength(TextLimits.GenreName)]
    public required string Name
    {
        get => field;
        set => field = TextCleanup.Trim(value);
    } = string.Empty;
}
