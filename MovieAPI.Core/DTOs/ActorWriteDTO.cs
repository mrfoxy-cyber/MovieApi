using System.ComponentModel.DataAnnotations;

namespace MovieAPI.Core.DTOs;

public class ActorWriteDTO
{
    [Required]
    public required string Name { get; set; }

    [Required]
    public required string LastName { get; set; }

    public string? StageName { get; set; }

    public DateTime? BirthDate { get; set; }
}