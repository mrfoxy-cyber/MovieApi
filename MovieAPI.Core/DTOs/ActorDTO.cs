using System.ComponentModel.DataAnnotations;

namespace MovieAPI.Core.DTOs;

public class ActorDTO
{
    public int Id { get; set; }
    public string? StageName { get; set; }

    [Required]
    public required string Name { get; set; }

    [Required]
    public required string LastName { get; set; }

    public DateTime? BirthDate { get; set; }
}
