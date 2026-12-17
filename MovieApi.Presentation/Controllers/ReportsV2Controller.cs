using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs.Reports;
using MovieAPI.Core.Errors;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Counts and averages include archived ratings. Nested review lists show only active reviews. Pages contain up to 100 results.</summary>
/// <remarks>
/// Both route prefixes reach the same v2 actions. ASP.NET Core binds and validates the query.
/// Paging starts at page 1 with 10 items. Larger page sizes are capped at 100 and values below 1 return 400.
/// ReportService forwards the read to ReportRepository. The controller handles HTTP responses only.
/// A page beyond the results returns 200 with an empty items array. The single-movie lookup can return 404.
/// </remarks>
[ApiController]
[Route("api/reports")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/reports")]
public class ReportsV2Controller(IServiceManager services, ILogger<ReportsV2Controller> logger) : ControllerBase
{
    /// <summary>Finds up to five top-rated movies per genre.</summary>
    /// <remarks>
    /// Each genre contributes up to five rated movies. Higher average wins, followed by more ratings
    /// and then lower movie ID. One five-star review can outrank hundreds averaging 4.9.
    /// Archived ratings count. Paging applies to the combined list ordered by genre ID, so a page may split a genre.
    /// </remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of rated movies grouped by genre ID, with review counts and average ratings.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    [HttpGet("movies/top5pergenre")]
    [ProducesResponseType<PagedResult<MovieReportDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<MovieReportDTO>>> GetTopFivePerGenre([FromQuery] PagingParameters paging) =>
        ReportPage(nameof(GetTopFivePerGenre), await services.Reports.GetTopFivePerGenreAsync(paging));

    /// <summary>Calculates the average review score for each genre.</summary>
    /// <remarks>
    /// Each retained review has equal weight, including archived reviews. If one film has a 5 and
    /// another has three 1s, the genre average is (5 + 1 + 1 + 1) / 4 = 2.
    /// Films with more reviews have more influence. Genres without ratings have a null average
    /// and appear last. Equal averages sort by ascending genre ID.
    /// </remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of genres ordered by descending average rating.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    [HttpGet("movies/average-ratings")]
    [ProducesResponseType<PagedResult<GenreReportDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<GenreReportDTO>>> GetAverageRatings([FromQuery] PagingParameters paging) =>
        ReportPage(nameof(GetAverageRatings), await services.Reports.GetAverageRatingsAsync(paging));

    /// <summary>Ranks actors by the number of movies they appear in.</summary>
    /// <remarks>
    /// Count movie credits per actor ID, highest first. Ties favor the lower actor ID.
    /// Separate stage identities for the same person are counted separately. Uncredited actors are excluded.
    /// </remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of actors with at least one movie credit, highest count first.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    [HttpGet("actors/most-active")]
    [ProducesResponseType<PagedResult<ActorReportDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ActorReportDTO>>> GetMostActiveActors([FromQuery] PagingParameters paging) =>
        ReportPage(nameof(GetMostActiveActors), await services.Reports.GetMostActiveActorsAsync(paging));

    /// <summary>Finds the longest movie for each production country.</summary>
    /// <remarks>
    /// Each stored country contributes one movie. Missing and space-only values are excluded.
    /// The lower movie ID breaks duration ties. Country aliases such as USA and United States can form separate groups.
    /// </remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of movies ordered by country.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    [HttpGet("movies/longest-per-country")]
    [ProducesResponseType<PagedResult<MovieReportDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<MovieReportDTO>>> GetLongestPerCountry([FromQuery] PagingParameters paging) =>
        ReportPage(nameof(GetLongestPerCountry), await services.Reports.GetLongestPerCountryAsync(paging));

    /// <summary>Finds the movie with the most reviews.</summary>
    /// <remarks>
    /// The highest retained review count wins. Ties favor the lower movie ID.
    /// Only active reviews appear in the nested list, so reviewCount can exceed its length.
    /// </remarks>
    /// <response code="200">The movie with active reviews. The count and average include archived ratings.</response>
    /// <response code="404">No movie has a review.</response>
    [HttpGet("movies/with-most-reviews")]
    [ProducesResponseType<MovieReportDTO>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieReportDTO>> GetMovieWithMostReviews()
    {
        var movie = await services.Reports.GetMovieWithMostReviewsAsync();
        logger.LogDebug("Most reviewed movie lookup completed. Found: {Found}", movie is not null);
        return movie is null
            ? Problem(statusCode: 404, title: ApiMessages.ResourceNotFoundTitle, detail: ErrorMessages.NoReviewedMovies)
            : Ok(movie);
    }

    /// <summary>Ranks genres by movie count.</summary>
    /// <remarks>
    /// Popularity measures catalog size. Genres with more movies rank first, with lower genre ID breaking ties.
    /// Empty genres are included. Ratings and review counts are returned for context and do not affect rank.
    /// </remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of genres with the most common genres first.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    [HttpGet("genres/popular")]
    [ProducesResponseType<PagedResult<GenreReportDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<GenreReportDTO>>> GetPopularGenres([FromQuery] PagingParameters paging) =>
        ReportPage(nameof(GetPopularGenres), await services.Reports.GetPopularGenresAsync(paging));

    private OkObjectResult ReportPage<T>(string report, PagedResult<T> page)
    {
        logger.LogDebug("Returning {Count} rows on page {Page} of {Report}", page.Items.Count, page.CurrentPage, report);
        return Ok(page);
    }
}
