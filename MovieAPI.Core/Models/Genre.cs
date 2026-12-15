namespace MovieAPI.Core.Models
{
    /// <businessRule id="BR-010" enforcedBy="database" source="FK_MovieMetadata_Genre_GenreId">
    /// A genre cannot be deleted while a movie uses it.
    /// </businessRule>
    public class Genre
    {
        public int Id { get; set; }
        public required string Name { get; set; }
    }
}
