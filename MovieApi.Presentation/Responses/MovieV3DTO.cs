namespace MovieAPI.Presentation.Responses;

// A small V3 response demonstrating a changed public contract.
public class MovieV3DTO
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public int ReleaseYear { get; set; }
}
