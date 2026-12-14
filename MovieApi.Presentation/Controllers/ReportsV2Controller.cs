using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs.Reports;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

[ApiController]
[Route("api/reports")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/reports")]
public class ReportsV2Controller(IServiceManager services) : ControllerBase
{
    /// <summary>Up to five rated movies per genre, ranked before paging.</summary>
    [HttpGet("movies/top5pergenre")]
    public async Task<ActionResult<PagedResult<MovieReportDTO>>> GetTopFivePerGenre([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetTopFivePerGenreAsync(paging));

    /// <summary>Average of all review scores in each genre; null when there are no reviews.</summary>
    [HttpGet("movies/average-ratings")]
    public async Task<ActionResult<PagedResult<GenreReportDTO>>> GetAverageRatings([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetAverageRatingsAsync(paging));

    [HttpGet("actors/most-active")]
    public async Task<ActionResult<PagedResult<ActorReportDTO>>> GetMostActiveActors([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetMostActiveActorsAsync(paging));

    /// <summary>One longest movie per known production country. Equal durations use the lowest movie ID.</summary>
    [HttpGet("movies/longest-per-country")]
    public async Task<ActionResult<PagedResult<MovieReportDTO>>> GetLongestPerCountry([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetLongestPerCountryAsync(paging));

    [HttpGet("movies/with-most-reviews")]
    public async Task<ActionResult<MovieReportDTO>> GetMovieWithMostReviews()
    {
        var movie = await services.Reports.GetMovieWithMostReviewsAsync();
        return movie is null
            ? Problem(statusCode: 404, title: ErrorMessages.ResourceNotFoundTitle, detail: ErrorMessages.NoReviewedMovies)
            : Ok(movie);
    }

    [HttpGet("genres/popular")]
    public async Task<ActionResult<PagedResult<GenreReportDTO>>> GetPopularGenres([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetPopularGenresAsync(paging));
}
