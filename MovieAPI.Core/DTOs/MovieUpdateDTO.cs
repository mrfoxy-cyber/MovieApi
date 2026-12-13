namespace MovieAPI.Core.DTOs
{
    using System.ComponentModel.DataAnnotations;

    public class MovieUpdateDTO
    {
        [Required(ErrorMessage = "Please enter a movie title.")]
        public string Title
        {
            get => field;
            set => field = TextCleanup.Trim(value);
        } = string.Empty;

        [Range(1, 9999)]
        public int Year { get; set; }

        [Range(1, int.MaxValue)]
        public int GenreId { get; set; }

        [Range(1, int.MaxValue)]
        public int Duration { get; set; }
    }
}
