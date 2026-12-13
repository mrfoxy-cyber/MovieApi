namespace MovieAPI.Core.DTOs
{
    using System.ComponentModel.DataAnnotations;

    public class MovieCreateV2DTO : IValidatableObject
    {
        [Required(ErrorMessage = "Please enter a movie title.")]
        public required string Title
        {
            get => field;
            set => field = TextCleanup.Trim(value);
        } = string.Empty;

        [Range(1, 3000)]
        public int Year { get; set; }

        [Range(1, int.MaxValue)]
        public int? GenreId { get; set; }

        public string? Genre
        {
            get => field;
            set => field = value is null ? null : TextCleanup.Trim(value);
        }

        [Range(1, int.MaxValue)]
        public int Duration { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (GenreId is null && string.IsNullOrWhiteSpace(Genre))
            {
                yield return new ValidationResult(
                    "Provide a genre name or a genre ID.",
                    new[] { nameof(Genre), nameof(GenreId) });
            }
        }
    }
}
