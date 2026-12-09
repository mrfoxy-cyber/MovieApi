namespace MovieAPI.Core.DTOs
{
    public class ActorDTO
    {
        public int Id { get; set; }
        public string? StageName { get; set; }
        public required string Name { get; set; }
        public required string LastName { get; set; }
        public DateTime? BirthDate { get; set; }
    }
}
