using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Models;

namespace MovieAPI.Core.DTOs;

public sealed class GenreCreateDTO
{
    [Required]
    [MaxLength(TextLimits.GenreName)]
    public required string Name
    {
        get => field;
        set => field = TextCleanup.Trim(value);
    } = string.Empty;
}
