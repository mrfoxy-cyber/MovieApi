namespace MovieAPI.Core.DTOs;

public class GenreDTO
{
    public int Id { get; set; }
    public required string Name
    {
        get => field;
        set => field = TextCleanup.Trim(value);
    } = string.Empty;
}
