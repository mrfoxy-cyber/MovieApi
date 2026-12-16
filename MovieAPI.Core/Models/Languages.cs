namespace MovieAPI.Core.Models
{
    public class Languages : TimestampedEntity
    {
        public int Id { get; set; }
        public required string Name { get; set; }
    }
}
