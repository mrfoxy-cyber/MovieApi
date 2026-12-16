using MovieAPI.Contracts.Repositories;

namespace MovieAPI.Contracts.DTOs;

public class MovieDTO : MovieSummaryDTO, IMovieWrite
{
    public string? ReviewLimitNotice { get; set; }

    public List<ActorDTO> Actors { get; set; } = [];
    public List<ReviewDTO> Reviews { get; set; } = [];

    public MovieDTO Copy() => (MovieDTO)MemberwiseClone();
}
