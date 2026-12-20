using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using MovieAPI.ApiContracts.Genres;
using MovieAPI.ApiContracts.Movies.Requests;
using MovieAPI.ApiContracts.Movies;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.ApiContracts.Pagination;
using MovieApi.Blazor.Contracts;
using MovieApi.Blazor.Contracts.Snapshots;
using MovieApi.Blazor.Services.Mapping;

namespace MovieApi.Blazor.Services;

public sealed class MovieService(IHttpClientFactory factory) : IMovieService
{
    public async Task<MovieListSnapshot> GetMoviesAsync(
        int page, string search, string genre, string viewingCountry, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        using var client = factory.CreateClient("MovieApi");
        var url = $"api/v2/movies?page={page}&withActors=true&withReviews=true&withDetails=true";
        if (!string.IsNullOrWhiteSpace(search)) url += $"&search={Uri.EscapeDataString(search.Trim())}";
        if (genre.Length > 0) url += $"&genre={Uri.EscapeDataString(genre)}";
        if (viewingCountry.Length > 0) url += $"&viewingCountry={Uri.EscapeDataString(viewingCountry)}";

        var movies = await ReadAsync<PagedResponse<MovieDetailsResponse>>(client, url, cancellationToken);
        var items = movies.Items.Select(movie => MovieSnapshotMapper.From(movie, client.BaseAddress!, viewingCountry));
        return new MovieListSnapshot(items.ToImmutableArray(), movies.TotalItems, movies.CurrentPage, movies.TotalPages);
    }

    public async Task<ImmutableArray<GenreSnapshot>> GetGenresAsync(CancellationToken cancellationToken)
    {
        using var client = factory.CreateClient("MovieApi");
        var genres = new List<GenreSnapshot>();
        for (var page = 1; ; page++)
        {
            var result = await ReadAsync<PagedResponse<GenreResponse>>(client,
                $"api/v2/genres?page={page}&pageSize=100", cancellationToken);
            genres.AddRange(result.Items.Select(genre => new GenreSnapshot(genre.Id, genre.Name)));
            if (page >= result.TotalPages) return genres.OrderBy(g => g.Name).ToImmutableArray();
        }
    }

    public async Task<AgeOptionsSnapshot> GetAgeOptionsAsync(CancellationToken cancellationToken)
    {
        using var client = factory.CreateClient("MovieApi");
        var options = await ReadAsync<AgeOptionsResponse>(client, "api/v2/movies/age-options", cancellationToken);
        return new(options.InitialMinimumAge, options.MaximumAge, options.Countries
            .OrderBy(item => item.Value).Select(item => new ViewingCountrySnapshot(item.Key, item.Value)).ToImmutableArray());
    }

    private static async Task<T> ReadAsync<T>(
        HttpClient client, string url, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await client.GetFromJsonAsync<T>(url, cancellationToken)
                ?? throw new MovieLoadException("MovieAPI returned an empty response.");
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException)
        {
            throw new MovieLoadException("MovieAPI could not return the requested data.", ex);
        }
    }

    private static CountryAgeRating[] ToOverrides(MovieDraft movie) =>
        movie.AgeOverrides.Select(a => new CountryAgeRating(a.CountryCode, a.MinimumAge)).ToArray();

    public Task<SaveMovieResult> CreateAsync(MovieDraft movie, CancellationToken cancellationToken)
    {
        var request = new CreateMovieRequest(movie.Title, movie.Year, movie.DurationSeconds,
            movie.GenreId, movie.Country, movie.DefaultMinimumAge, ToOverrides(movie));
        return SaveAsync(client => client.PostAsJsonAsync("api/v2/movies", request, cancellationToken));
    }

    public Task<SaveMovieResult> UpdateAsync(int id, MovieDraft movie, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(id, 1);
        var request = new UpdateMovieRequest(movie.Title, movie.Year, movie.DurationSeconds,
            movie.GenreId, movie.Country, movie.DefaultMinimumAge, ToOverrides(movie));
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
