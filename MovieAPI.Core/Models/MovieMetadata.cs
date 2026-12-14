namespace MovieAPI.Core.Models
{
    public class MovieMetadata
    {
        public int Id { get; set; }
        public required string Title { get; set; }
        public int Year { get; set; }
        public int GenreId { get; set; }

        public Genre Genre { get; set; } = null!; // Navigation property for genre
        public int Duration { get; set; } // Duration in seconds
        public string? Country { get; set; } // Optional production country

        public ICollection<Actor> Actors { get; set; } = new List<Actor>();

        public ICollection<Review> Reviews { get; set; } = new List<Review>();

        public MovieDetails? Details { get; set; } // Navigation property for movie details

        /// <summary>Gets the cast size limit for this movie's genre.</summary>
        /// <value>The maximum number of actors, or <see langword="null"/> if no limit applies.</value>
        /// <remarks>
        /// Business rule: A documentary may have up to 10 actors.
        /// Once its cast has 10 actors, assigning another actor must be rejected.
        /// </remarks>
        public int? CastLimit => Genre.Name.ToUpperInvariant() switch
        {
            "DOCUMENTARY" => 10,
            _ => null
        };

        /// <summary>Gets the budget limit for this movie's genre and the given currency.</summary>
        /// <param name="currencyCode">The currency in which the budget is expressed.</param>
        /// <returns>The maximum amount, or <see langword="null"/> if no limit is defined.</returns>
        /// <remarks>
        /// Business rule: A documentary may have a budget of up to and including
        /// 1,000,000 in SEK, USD, or EUR. The limit applies in the budget's own currency.
        /// </remarks>
        public decimal? GetBudgetLimit(string currencyCode) =>
            (Genre.Name.ToUpperInvariant(), currencyCode.ToUpperInvariant()) switch
            {
                ("DOCUMENTARY", "SEK" or "USD" or "EUR") => 1_000_000m,
                _ => null
            };



    }
}
