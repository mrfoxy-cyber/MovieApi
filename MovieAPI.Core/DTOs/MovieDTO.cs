namespace MovieAPI.Core.DTOs
{
    public class MovieDTO
    {
        public int Id { get; set; }
        public required string Title
        {
            get => field;
            set => field = TextCleanup.Trim(value);
        } = string.Empty;
        public int Year { get; set; }
        public string Genre
        {
            get => field;
            set => field = TextCleanup.Trim(value);
        } = string.Empty;
        public int Duration { get; set; }


    }
}
