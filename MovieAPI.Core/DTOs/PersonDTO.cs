namespace MovieAPI.Core.DTOs;

public class PersonDTO
{
    public int Id { get; set; }
    [System.ComponentModel.DataAnnotations.Required]
    public required string Name { get; set; }
    [System.ComponentModel.DataAnnotations.Required]
    public required string LastName { get; set; }
    public DateTime? BirthDate { get; set; }
}
