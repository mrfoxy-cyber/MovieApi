using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.DTOs;

public class ActorDTO
{
    public int Id { get; set; }
    [MaxLength(TextLimits.StageName)]
    public string? StageName { get; set; }

    [Required]
    [MaxLength(TextLimits.PersonName)]
    public required string Name { get; set; }

    [Required]
    [MaxLength(TextLimits.PersonName)]
    public required string LastName { get; set; }

    public DateTime? BirthDate { get; set; }
}
