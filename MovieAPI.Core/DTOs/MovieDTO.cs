using System.Text.Json.Serialization;

namespace MovieAPI.Core.DTOs;

public class MovieDTO : MovieSummaryDTO
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReviewLimitNotice { get; set; }

    [JsonPropertyOrder(1)]
    public List<ActorDTO> Actors { get; set; } = [];
    [JsonPropertyOrder(2)]
    public List<ReviewDTO> Reviews { get; set; } = [];

    public MovieDTO Copy() => (MovieDTO)MemberwiseClone();
}
