namespace MovieAPI.Core.Models
{
    public class Review : TimestampedEntity
    {
        public int Id { get; set; }

        public int MovieId { get; set; }
        public DateTimeOffset? ArchivedAtUtc { get; private set; }
        public string? Comment { get; set; }

        public int ReviewerId { get; set; } //person who made the review

        // In Review
        public Person Reviewer { get; set; } = null!;
        public Rating Rating { get; set; } // Rating out of 5
    }
}
