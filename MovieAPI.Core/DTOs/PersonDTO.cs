using System.ComponentModel.DataAnnotations;
using MovieAPI.Core.Models;

namespace MovieAPI.Core.DTOs;

public class PersonDTO
{
    public int Id { get; set; }
    [Required, MaxLength(TextLimits.PersonName)]
    public required string Name { get; set; }
    [Required, MaxLength(TextLimits.PersonName)]
    public required string LastName { get; set; }
    public DateTime? BirthDate { get; set; }
}
