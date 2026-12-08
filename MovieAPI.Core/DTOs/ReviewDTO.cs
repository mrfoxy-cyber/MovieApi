namespace MovieAPI.Core.DTOs
{
    public class ReviewDTO
    {
        public int Id { get; set; }
        public required string ReviewerName { get; set; }
        public string? Comment { get; set; }
        public int Rating { get; set; }
    }
}
