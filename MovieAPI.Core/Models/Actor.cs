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

        public ICollection<Movie> Movies { get; set; } = new List<Movie>(); // Navigation property for the movies the actor has acted in
    }
}
