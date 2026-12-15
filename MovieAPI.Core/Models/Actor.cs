namespace MovieAPI.Core.Models
{
    using System.ComponentModel.DataAnnotations;
    using System.ComponentModel.DataAnnotations.Schema;
    using System.Security.Cryptography.X509Certificates;


    public class Actor
    {
        public int Id { get; set; }

        // C# callers must supply Person when constructing an Actor.
        // EF queries must still load this navigation, for example with Include(actor => actor.Person).
        public required Person Person { get; init; }

        [NotMapped]
        public string DisplayName =>
                        StageName ?? $"{Person.Name} {Person.LastName}";

        public string? StageName { get; set; }

        /// <businessRule id="BR-009" enforcedBy="database" source="FK_MovieActor_Actor_ActorId">
        /// An actor cannot be deleted while assigned to a movie.
        /// </businessRule>
        public ICollection<MovieMetadata> Movies { get; set; } = new List<MovieMetadata>();
    }
}
