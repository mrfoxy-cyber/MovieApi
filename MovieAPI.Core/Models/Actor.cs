namespace MovieAPI.Core.Models
{
    public class Actor : TimestampedEntity
    {
        public int Id { get; set; }

        // C# callers must supply Person when constructing an Actor.
        // EF queries must still load this navigation, for example with Include(actor => actor.Person).
        public required Person Person { get; init; }

        public string DisplayName =>
                        StageName ?? $"{Person.Name} {Person.LastName}";

        public string? StageName { get; set; }

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-009']" />
        public ICollection<MovieMetadata> Movies { get; set; } = new List<MovieMetadata>();
    }
}
