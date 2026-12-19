using MovieAPI.ApiContracts.Genres;
using MovieAPI.ApiContracts.Movies.Requests;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.ApiContracts.Pagination;
using System.Net.Http.Json;

namespace MovieApi.Blazor.Services;

public class MovieService(IHttpClientFactory factory)
{
    public async Task<PagedResponse<MovieSummaryResponse>> GetMoviesAsync(
        int page = 1, string search = "", string genre = "", CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        using var client = factory.CreateClient("MovieApi");
        var url = $"api/v2/movies?page={page}&withActors=false&withReviews=false&withDetails=false";
        if (!string.IsNullOrWhiteSpace(search)) url += $"&search={Uri.EscapeDataString(search.Trim())}";
        if (genre.Length > 0) url += $"&genre={Uri.EscapeDataString(genre)}";

        var movies = await client.GetFromJsonAsync<PagedResponse<MovieSummaryResponse>>(url, cancellationToken)
            ?? throw new InvalidOperationException("MovieAPI returned an empty response.");

        // Images are fetched by the browser. Resolve API-relative paths before handing them to the UI.
        return movies with
        {
            Items = movies.Items.Select(movie => movie.PosterUrl is { Length: > 0 } path
                ? movie with { PosterUrl = new Uri(client.BaseAddress!, path).AbsoluteUri }
                : movie).ToArray()
        };
    }

    public async Task<IReadOnlyList<GenreResponse>> GetGenresAsync()
    {
        using var client = factory.CreateClient("MovieApi");
        var genres = new List<GenreResponse>();
        for (var page = 1; ; page++)
        {
            var result = await client.GetFromJsonAsync<PagedResponse<GenreResponse>>(
                $"api/v2/genres?page={page}&pageSize=100")
                ?? throw new InvalidOperationException("Missing genres.");
            genres.AddRange(result.Items);
            if (page >= result.TotalPages) return genres.OrderBy(g => g.Name).ToArray();
        }
    }

    public async Task<MovieDetailsResponse> GetDetailsAsync(int id)
    {
        using var client = factory.CreateClient("MovieApi");
        return await client.GetFromJsonAsync<MovieDetailsResponse>($"api/v2/movies/{id}?withActors=true")
            ?? throw new InvalidOperationException("Missing movie details.");
    }

    public async Task CreateAsync(CreateMovieRequest movie)
    {
        using var client = factory.CreateClient("MovieApi");
        using var result = await client.PostAsJsonAsync("api/v2/movies", movie);
        result.EnsureSuccessStatusCode();
    }
}
