namespace MovieAPI.Core.Models;

// The viewing region is independent of the movie's production country.
public sealed class MovieAgeOverride : TimestampedEntity
{
    public int Id { get; set; }
    public int MovieId { get; set; }
    public required string CountryCode { get; set; }
    public int MinimumAge { get; set; }
}
