using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Models;

namespace MovieAPI.Core.DTOs;

public class GenreDTO
{
    public int Id { get; set; }
    [MaxLength(TextLimits.GenreName)]
    public required string Name
    {
        get => field;
        set => field = TextCleanup.Trim(value);
    } = string.Empty;
}
