namespace MovieAPI.Core.Models
{
    public class MovieMetadata
    {
        public int Id { get; set; }

        /// <businessRule id="BR-001" enforcedBy="service" source="ValidationService.ValidateUniqueTitleAsync">
        /// Creating or renaming a movie must not reuse another movie's title.
        /// </businessRule>
        public required string Title { get; set; }
        public int Year { get; set; }
        public int GenreId { get; set; }

        public Genre Genre { get; set; } = null!; // Navigation property for genre
        public int Duration { get; set; } // Duration in seconds
        public string? Country { get; set; } // Optional production country

        /// <businessRule id="BR-002" enforcedBy="database" source="PK_MovieActor">
        /// An actor can appear only once in the same movie's cast.
        /// </businessRule>
        public ICollection<Actor> Actors { get; set; } = new List<Actor>();

        /// <businessRule id="BR-003" enforcedBy="service" source="ReviewService.CreateReviewAsync">
        /// A movie can have at most 10 reviews.
        /// </businessRule>
        public ICollection<Review> Reviews { get; set; } = new List<Review>();

        /// <businessRule id="BR-004" enforcedBy="database" source="IX_MovieDetails_MovieId">
        /// A movie can have at most one details record.
        /// </businessRule>
        public MovieDetails? Details { get; set; }

        /// <summary>Gets the cast size limit for this movie's genre.</summary>
        /// <value>The maximum number of actors, or <see langword="null"/> if no limit applies.</value>
        /// <businessRule id="BR-005" enforcedBy="service" source="ValidationService.ValidateCastLimit, ActorService.AddActorToMovieAsync">
        /// A documentary can have at most 10 actors, including when a movie changes genre.
        /// </businessRule>
        public int? CastLimit => Genre.Name.ToUpperInvariant() switch
        {
            "DOCUMENTARY" => 10,
            _ => null
        };

        /// <summary>Gets the budget limit for this movie's genre and the given currency.</summary>
        /// <param name="currencyCode">The currency in which the budget is expressed.</param>
        /// <returns>The maximum amount, or <see langword="null"/> if no limit is defined.</returns>
        /// <businessRule id="BR-006" enforcedBy="service" source="ValidationService.ValidateBudgetLimit">
        /// A documentary's budget cannot exceed 1,000,000 in SEK, USD or EUR.
        /// The limit applies in the budget's own currency.
        /// </businessRule>
        public decimal? GetBudgetLimit(string currencyCode) =>
            (Genre.Name.ToUpperInvariant(), currencyCode.ToUpperInvariant()) switch
            {
                ("DOCUMENTARY", "SEK" or "USD" or "EUR") => 1_000_000m,
                _ => null
            };



    }
}
