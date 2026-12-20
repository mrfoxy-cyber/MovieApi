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

    public Task<SaveMovieResult> CreateAsync(MovieDraft movie, CancellationToken cancellationToken)
    {
        var request = new CreateMovieRequest(movie.Title, movie.Year, movie.DurationSeconds,
            movie.GenreId, movie.Country);
        return SaveAsync(client => client.PostAsJsonAsync("api/v2/movies", request, cancellationToken));
    }

    public Task<SaveMovieResult> UpdateAsync(int id, MovieDraft movie, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(id, 1);
        var request = new UpdateMovieRequest(movie.Title, movie.Year, movie.DurationSeconds,
            movie.GenreId, movie.Country);
        return SaveAsync(client => client.PutAsJsonAsync($"api/v2/movies/{id}", request, cancellationToken));
    }

    public async Task<DeleteMovieResult> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(id, 1);
        using var client = factory.CreateClient("MovieApi");
        try
        {
            using var response = await client.DeleteAsync($"api/v2/movies/{id}", cancellationToken);
            return response.StatusCode switch
            {
                HttpStatusCode.NoContent => DeleteMovieResult.Deleted,
                HttpStatusCode.NotFound => DeleteMovieResult.NotFound,
                _ => DeleteMovieResult.Failed
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return DeleteMovieResult.Failed;
        }
    }

    private async Task<SaveMovieResult> SaveAsync(Func<HttpClient, Task<HttpResponseMessage>> send)
    {
        using var client = factory.CreateClient("MovieApi");
        try
        {
            using var result = await send(client);
            if (result.StatusCode == HttpStatusCode.Conflict) return SaveMovieResult.DuplicateTitle;
            if (result.StatusCode == HttpStatusCode.NotFound)
                return new(false, "This movie could not be found. Close the form and refresh the library.");
            if (result.StatusCode == HttpStatusCode.BadRequest)
                return new(false, "Check the movie fields. The genre must also fit the existing cast and budget.");
            if (!result.IsSuccessStatusCode) return SaveMovieResult.Failed;
            return result.Headers.TryGetValues("X-Review-Limit-Notice", out var notices)
                ? new(true, notices.FirstOrDefault())
                : SaveMovieResult.Saved;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return SaveMovieResult.Failed;
        }
    }
}
