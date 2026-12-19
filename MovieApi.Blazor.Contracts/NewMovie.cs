namespace MovieApi.Blazor.Contracts;

public sealed record NewMovie(string Title, int Year, int Minutes, int GenreId, string? Country);

public enum SaveMovieResult { Saved, DuplicateTitle, Failed }
