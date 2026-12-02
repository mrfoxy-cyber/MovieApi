namespace MovieAPI.Models
{
    public class MovieRole
    {
        int Id { get; set; }

        int MovieId { get; set; } // Foreign key to the Movie entity

        string Name { get; set; } // Name of the role played in the movie
    }
}
