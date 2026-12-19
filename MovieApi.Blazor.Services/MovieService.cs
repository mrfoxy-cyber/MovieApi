using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.ApiContracts.Pagination;
using System.Net.Http.Json;

namespace MovieApi.Blazor.Services;

public class MovieService(IHttpClientFactory factory)
{
    public async Task<PagedResponse<MovieSummaryResponse>> GetMoviesAsync(int page = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        using var client = factory.CreateClient("MovieApi");

        var movies = await client
            .GetFromJsonAsync<PagedResponse<MovieSummaryResponse>>(
                $"api/v2/movies?page={page}&withActors=false&withReviews=false&withDetails=false");

        return movies ?? throw new InvalidOperationException(
            "MovieAPI returned an empty response.");
    }
}
