namespace MovieAPI.Core.Models
{
    public class Currencies : TimestampedEntity
    {
        public int Id { get; set; }
        public required string Name { get; set; }
    }
}
