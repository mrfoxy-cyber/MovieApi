using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.ApiContracts.Pagination;
using System.Net.Http.Json;

namespace MovieApi.Blazor.Services;

public class MovieService(IHttpClientFactory factory)
{
    public async Task<PagedResponse<MovieSummaryResponse>> GetMoviesAsync()
    {
        using var client = factory.CreateClient("MovieApi");

        var movies = await client
            .GetFromJsonAsync<PagedResponse<MovieSummaryResponse>>(
                "api/v2/movies?withActors=false&withReviews=false&withDetails=false");

        return movies ?? throw new InvalidOperationException(
            "MovieAPI returned an empty response.");
    }
}
