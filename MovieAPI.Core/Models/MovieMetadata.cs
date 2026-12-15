namespace MovieAPI.Core.Models
{
    public class MovieMetadata
    {
        public int Id { get; set; }

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-001']" />
        public required string Title { get; set; }
        public int Year { get; set; }
        public int GenreId { get; set; }

        public Genre Genre { get; set; } = null!; // Navigation property for genre
        public int Duration { get; set; } // Duration in seconds
        public string? Country { get; set; } // Optional production country

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-002']" />
        public ICollection<Actor> Actors { get; set; } = new List<Actor>();

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-003']" />
        public ICollection<Review> Reviews { get; set; } = new List<Review>();

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-004']" />
        public MovieDetails? Details { get; set; }

        /// <summary>Gets the cast size limit for this movie's genre.</summary>
        /// <value>The maximum number of actors, or <see langword="null"/> if no limit applies.</value>
        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-005']" />
        public int? CastLimit => Genre.Name.ToUpperInvariant() switch
        {
            "DOCUMENTARY" => 10,
            _ => null
        };

        /// <summary>Gets the budget limit for this movie's genre and the given currency.</summary>
        /// <param name="currencyCode">The currency in which the budget is expressed.</param>
        /// <returns>The maximum amount, or <see langword="null"/> if no limit is defined.</returns>
        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-006']" />
        public decimal? GetBudgetLimit(string currencyCode) =>
            (Genre.Name.ToUpperInvariant(), currencyCode.ToUpperInvariant()) switch
            {
                ("DOCUMENTARY", "SEK" or "USD" or "EUR") => 1_000_000m,
                _ => null
            };



    }
}
