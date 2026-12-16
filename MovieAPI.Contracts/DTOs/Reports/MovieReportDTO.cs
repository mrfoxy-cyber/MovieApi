namespace MovieAPI.Contracts.DTOs.Reports;

// Reuse the movie contract and add only the calculated report values.
public class MovieReportDTO
{
    /// <summary>The nested review list contains active reviews only.</summary>
    public required MovieDTO Movie { get; set; }
    /// <summary>Mean of all retained scores, including archived ones. Null if the movie has no ratings.</summary>
    public double? AverageRating { get; set; }
    /// <summary>Number of scores used for the average. This can exceed Movie.Reviews.Count.</summary>
    public int ReviewCount { get; set; }
}
