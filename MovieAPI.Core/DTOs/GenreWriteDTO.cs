using System.ComponentModel.DataAnnotations;

namespace MovieAPI.Core.DTOs;

public class GenreWriteDTO
{
    [Required]
    public required string Name { get; set; }
}
