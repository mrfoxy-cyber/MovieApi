using System.Collections.Immutable;

namespace MovieApi.Blazor.Contracts.Snapshots;

public sealed record GenreSnapshot(int Id, string Name);

public sealed record LibrarySnapshot(
    string Search,
    string Genre,
    bool ListView,
    int? Count,
    ImmutableArray<GenreSnapshot> Genres,
    string ViewingCountry = "",
    AgeOptionsSnapshot? AgeOptions = null)
{
    public bool HasGenres => !Genres.IsDefaultOrEmpty;
    public bool CanEdit => HasGenres && AgeOptions is not null;
    public bool HasFilters => Search.Length > 0 || Genre.Length > 0;
}
