using System.Collections.Immutable;
using MovieApi.Blazor.Contracts.Snapshots;

namespace MovieApi.Blazor.Contracts;

public interface IMovieService
{
    Task<MovieListSnapshot> GetMoviesAsync(int page, string search, string genre, CancellationToken cancellationToken);
    Task<ImmutableArray<GenreSnapshot>> GetGenresAsync(CancellationToken cancellationToken);
    Task<SaveMovieResult> CreateAsync(NewMovie movie, CancellationToken cancellationToken);
}
