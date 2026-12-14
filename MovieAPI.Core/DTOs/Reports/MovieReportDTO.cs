namespace MovieAPI.Core.DTOs.Reports;

// Reuse the movie contract and add only the calculated report values.
public class MovieReportDTO
{
    public required MovieDTO Movie { get; set; }
    public double? AverageRating { get; set; }
    public int ReviewCount { get; set; }
}
