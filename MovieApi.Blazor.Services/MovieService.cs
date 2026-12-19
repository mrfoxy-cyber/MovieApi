using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using MovieAPI.ApiContracts.Genres;
using MovieAPI.ApiContracts.Movies.Requests;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.ApiContracts.Pagination;
using MovieApi.Blazor.Contracts;
using MovieApi.Blazor.Contracts.Snapshots;
using MovieApi.Blazor.Services.Mapping;

namespace MovieApi.Blazor.Services;

public sealed class MovieService(IHttpClientFactory factory) : IMovieService
{
    public async Task<MovieListSnapshot> GetMoviesAsync(
        int page, string search, string genre, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        using var client = factory.CreateClient("MovieApi");
        var url = $"api/v2/movies?page={page}&withActors=true&withReviews=true&withDetails=true";
        if (!string.IsNullOrWhiteSpace(search)) url += $"&search={Uri.EscapeDataString(search.Trim())}";
        if (genre.Length > 0) url += $"&genre={Uri.EscapeDataString(genre)}";

        var movies = await ReadPageAsync<MovieDetailsResponse>(client, url, cancellationToken);
        var items = movies.Items.Select(movie => MovieSnapshotMapper.From(movie, client.BaseAddress!));
        return new MovieListSnapshot(items.ToImmutableArray(), movies.TotalItems, movies.CurrentPage, movies.TotalPages);
    }

    public async Task<ImmutableArray<GenreSnapshot>> GetGenresAsync(CancellationToken cancellationToken)
    {
        using var client = factory.CreateClient("MovieApi");
        var genres = new List<GenreSnapshot>();
        for (var page = 1; ; page++)
        {
            var result = await ReadPageAsync<GenreResponse>(client,
                $"api/v2/genres?page={page}&pageSize=100", cancellationToken);
            genres.AddRange(result.Items.Select(genre => new GenreSnapshot(genre.Id, genre.Name)));
            if (page >= result.TotalPages) return genres.OrderBy(g => g.Name).ToImmutableArray();
        }
    }

    private static async Task<PagedResponse<T>> ReadPageAsync<T>(
        HttpClient client, string url, CancellationToken cancellationToken)
    {
        try
        {
            return await client.GetFromJsonAsync<PagedResponse<T>>(url, cancellationToken)
                ?? throw new MovieLoadException("MovieAPI returned an empty response.");
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException)
        {
            throw new MovieLoadException("MovieAPI could not return a page.", ex);
        }
    }

    public async Task<SaveMovieResult> CreateAsync(NewMovie movie, CancellationToken cancellationToken)
    {
        using var client = factory.CreateClient("MovieApi");
        var request = new CreateMovieRequest(movie.Title, movie.Year, checked(movie.Minutes * 60),
            movie.GenreId, movie.Country);
        try
        {
            using var result = await client.PostAsJsonAsync("api/v2/movies", request, cancellationToken);
            if (result.StatusCode == HttpStatusCode.Conflict) return SaveMovieResult.DuplicateTitle;
            return result.IsSuccessStatusCode ? SaveMovieResult.Saved : SaveMovieResult.Failed;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return SaveMovieResult.Failed;
        }
    }
}
