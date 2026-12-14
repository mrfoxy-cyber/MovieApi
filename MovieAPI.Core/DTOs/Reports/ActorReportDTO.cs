namespace MovieAPI.Core.DTOs.Reports;

public class ActorReportDTO
{
    public required ActorDTO Actor { get; set; }
    public int MovieCount { get; set; }
}
