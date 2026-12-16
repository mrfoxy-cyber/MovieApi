namespace MovieAPI.Core.Models
{
    public class Person : TimestampedEntity
    {
        public int Id { get; set; }

        public required string Name { get; set; }

        public required string LastName { get; set; }

        public DateTime? BirthDate { get; set; }
    }
}
