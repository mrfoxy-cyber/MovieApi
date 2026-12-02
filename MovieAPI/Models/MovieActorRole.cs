namespace MovieAPI.Models
{
    public class MovieActorRole
    {
        int MovieId { get; set; } // Foreign key to the Movie entity

        int ActorId { get; set; } // Foreign key to the Actor entity

        int MovieRoleId { get; set; } // Foreign key to the MovieRole entity
    }
}
