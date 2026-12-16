namespace MovieAPI.Core.Models
{
    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-010']" />
    public class Genre : TimestampedEntity
    {
        public const string Documentary = "Documentary";

        public int Id { get; set; }
        public required string Name { get; set; }
    }
}
