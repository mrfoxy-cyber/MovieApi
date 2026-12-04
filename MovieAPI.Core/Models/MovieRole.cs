namespace MovieAPI.Core.Models
{
    public class MovieRole
    {
        public int Id { get; set; }

        public int MovieId { get; set; } // Foreign key to the Movie entity

        public required string Name { get; set; } // Name of the role played in the movie
    }
}
