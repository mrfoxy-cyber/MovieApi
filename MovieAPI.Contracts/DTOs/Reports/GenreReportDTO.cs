namespace MovieAPI.Contracts.DTOs.Reports;

public class GenreReportDTO
{
    public required GenreDTO Genre { get; set; }
    /// <summary>All movies currently in the genre, including unrated ones.</summary>
    public int MovieCount { get; set; }
    /// <summary>Number of active and archived reviews across these movies.</summary>
    public int ReviewCount { get; set; }
    /// <summary>Each review contributes once. Null if no movie in this genre has ratings.</summary>
    public double? AverageRating { get; set; }
}
