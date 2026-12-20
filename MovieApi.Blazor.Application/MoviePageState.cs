using System.Collections.Immutable;
using MovieApi.Blazor.Contracts.Snapshots;

namespace MovieApi.Blazor.Application;

public sealed record MoviePageState
{
    public string Search { get; init; } = "";
    public string Genre { get; init; } = "";
    public string ViewingCountry { get; init; } = "";
    public AgeOptionsSnapshot? AgeOptions { get; init; }
    public bool AgeOptionsFailed { get; init; }
    public bool ListView { get; init; }
    public ImmutableArray<GenreSnapshot> Genres { get; init; } = [];
    public MovieListSnapshot? Movies { get; init; }
    public SelectedMovieSnapshot? SelectedMovie { get; init; }
    public MovieFormSnapshot? Form { get; init; }
    public DeleteMovieSnapshot? DeleteConfirmation { get; init; }
    public string? LibraryNotice { get; init; }
    public bool Loading { get; init; }
    public bool GenresFailed { get; init; }
    public int? FailedPage { get; init; }

    // Derive the inputs for the controls from the same state on every render.
    public LibrarySnapshot Library => new(Search, Genre, ListView, Movies?.TotalItems, Genres, ViewingCountry, AgeOptions);
}
