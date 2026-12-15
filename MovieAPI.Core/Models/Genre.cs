namespace MovieAPI.Core.Models
{
    /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-010']" />
    public class Genre
    {
        public int Id { get; set; }
        public required string Name { get; set; }
    }
}
