using System.Collections.Immutable;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieApi.Blazor.Contracts.Snapshots;

namespace MovieApi.Blazor.Services.Mapping;

// Translate wire-format values once, before the coordinator sees a movie.
public static class MovieSnapshotMapper
{
    public static MovieSnapshot From(MovieDetailsResponse movie, Uri baseAddress) => new(
        movie.Id,
        Display.Text(movie.Title),
        movie.Year,
        Display.Duration(movie.Duration),
        Display.Text(movie.Genre),
        Display.Text(movie.Country),
        movie.PosterUrl is { Length: > 0 } path ? new Uri(baseAddress, path).AbsoluteUri : null,
        DetailsFrom(movie),
        movie.Duration,
        movie.GenreId,
        movie.Country);

    private static MovieDetailsSnapshot DetailsFrom(MovieDetailsResponse movie)
    {
        var names = movie.Actors.Select(actor => Display.Text(actor.StageName, $"{actor.Name} {actor.LastName}"));
        return new MovieDetailsSnapshot(
            Display.Text(movie.Synopsis, "No synopsis yet."),
            Display.Text(movie.Language),
            Display.Text(string.Join(", ", names), "No cast listed."),
            movie.Reviews.Select(review => new ReviewSnapshot(
                Display.Text(review.ReviewerName), review.Rating,
                Display.Text(review.Comment, "No comment."))).ToImmutableArray());
    }
}
