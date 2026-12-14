namespace MovieAPI.Core.DTOs;

public class MovieDTO : MovieSummaryDTO
{
    public List<ActorDTO> Actors { get; set; } = [];
    public List<ReviewDTO> Reviews { get; set; } = [];

    public MovieDTO Copy() => (MovieDTO)MemberwiseClone();
}
