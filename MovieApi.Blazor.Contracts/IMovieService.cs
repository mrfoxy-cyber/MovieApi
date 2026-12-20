using System.Collections.Immutable;
using MovieApi.Blazor.Contracts.Snapshots;

namespace MovieApi.Blazor.Contracts;

public interface IMovieService
{
    Task<MovieListSnapshot> GetMoviesAsync(int page, string search, string genre, string viewingCountry, CancellationToken cancellationToken);
    Task<ImmutableArray<GenreSnapshot>> GetGenresAsync(CancellationToken cancellationToken);
    Task<AgeOptionsSnapshot> GetAgeOptionsAsync(CancellationToken cancellationToken);
    Task<SaveMovieResult> CreateAsync(MovieDraft movie, CancellationToken cancellationToken);
    Task<SaveMovieResult> UpdateAsync(int id, MovieDraft movie, CancellationToken cancellationToken);
    Task<DeleteMovieResult> DeleteAsync(int id, CancellationToken cancellationToken);
}

public enum DeleteMovieResult { Failed, Deleted, NotFound }
