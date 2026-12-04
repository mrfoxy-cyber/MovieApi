namespace MovieAPI.Core.Models
{
    public class MovieActorRole
    {
        public int MovieId { get; set; } // Foreign key to the Movie entity

        public int ActorId { get; set; } // Foreign key to the Actor entity

        public int MovieRoleId { get; set; } // Foreign key to the MovieRole entity
    }
}
