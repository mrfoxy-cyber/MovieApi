namespace MovieAPI.Presentation.Responses;

/// <summary>The compact v3 movie lookup exposes the release year as releaseYear.</summary>
public class MovieV3Response
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public int ReleaseYear { get; set; }
}
