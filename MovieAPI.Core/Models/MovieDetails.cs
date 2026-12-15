namespace MovieAPI.Core.Models
{
    public class MovieDetails
    {
        public int Id { get; set; }

        public int MovieId { get; set; }
        public required string Synopsis { get; set; }

        public int LanguageId { get; set; }

        public required Languages Language { get; set; } // Navigation property to the Languages entity

        /// <businessRule id="BR-007" enforcedBy="database" source="IX_MovieDetails_BudgetId">
        /// Two movies cannot share the same budget record.
        /// </businessRule>
        public int BudgetId { get; set; }
        public required Budget Budget { get; set; }
    }
}
