namespace MovieAPI.Core.Models
{
    public class MovieMetadata : TimestampedEntity
    {
        public const int MaxTitleLength = 450;
        public const int MaxCountryLength = 100;
        public const int MaxCreationYear = 3000;
        public const int MaxYear = 9999;
        public const int InitialMinimumAge = 18;
        public const int MaxMinimumAge = 99;

        public int Id { get; set; }

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-001']" />
        public required string Title { get; set; }
        public int Year { get; set; }
        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-011']" />
        public int GenreId { get; set; }

        public Genre Genre { get; set; } = null!; // Navigation property for genre
        public int Duration { get; set; } // Duration in seconds
        public string? Country { get; set; } // Optional production country
        public string? PosterPath { get; set; }
        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-012']" />
        public int DefaultMinimumAge { get; set; } = InitialMinimumAge;
        public ICollection<MovieAgeOverride> AgeOverrides { get; set; } = [];

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-002']" />
        public ICollection<Actor> Actors { get; set; } = new List<Actor>();

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-003']" />
        public ICollection<Review> Reviews { get; set; } = new List<Review>();

        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-004']" />
        public MovieDetails? Details { get; set; }
    }
}
