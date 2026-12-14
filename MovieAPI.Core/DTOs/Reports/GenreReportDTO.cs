namespace MovieAPI.Core.DTOs.Reports;

public class GenreReportDTO
{
    public required GenreDTO Genre { get; set; }
    public int MovieCount { get; set; }
    public int ReviewCount { get; set; }
    public double? AverageRating { get; set; }
}
