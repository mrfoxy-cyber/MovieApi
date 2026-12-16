namespace MovieAPI.Core.Models
{
    public class MovieDetails : TimestampedEntity
    {
        public int Id { get; set; }

        public int MovieId { get; set; }
        public required string Synopsis { get; set; }

        public int LanguageId { get; set; }

        public required Languages Language { get; set; } // Navigation property to the Languages entity

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-007']" />
        public int BudgetId { get; set; }
        public required Budget Budget { get; set; }
    }
}
