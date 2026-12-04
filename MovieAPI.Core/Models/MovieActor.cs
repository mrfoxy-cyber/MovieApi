namespace MovieAPI.Core.Models
{
    public class MovieActor
    {
        public int MovieId { get; set; } // Foreign key to the Movie entity

        public int ActorId { get; set; } // Foreign key to the Actor entity
    }
}
