using System.Collections.Immutable;
using MovieApi.Blazor.Contracts.Snapshots;

namespace MovieApi.Blazor.Contracts;

// The coordinator owns the target ID. The form only supplies editable fields.
public sealed record MovieDraft(string Title, int Year, int DurationSeconds, int GenreId, string? Country,
    int DefaultMinimumAge, ImmutableArray<CountryAgeSnapshot> AgeOverrides);

public sealed record SaveMovieResult(bool Succeeded, string? Message = null)
{
    public static SaveMovieResult Saved { get; } = new(true);
    public static SaveMovieResult DuplicateTitle { get; } = new(false, "A movie with that title already exists.");
    public static SaveMovieResult Failed { get; } = new(false, "Couldn't save the movie. Check the fields and your connection.");
}
