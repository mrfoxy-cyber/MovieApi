using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs.Reports;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Reports on movie ratings, cast activity, running times and genre popularity.</summary>
[ApiController]
[Route("api/reports")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/reports")]
public class ReportsV2Controller(IServiceManager services) : ControllerBase
{
    /// <summary>Finds up to five top-rated movies per genre.</summary>
    /// <remarks>Each genre is ranked by average rating before pagination. Ties favor more reviews, then the lower movie ID. Unrated movies are excluded.</remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of rated movies grouped by genre ID, with review counts and average ratings.</returns>
    [HttpGet("movies/top5pergenre")]
    public async Task<ActionResult<PagedResult<MovieReportDTO>>> GetTopFivePerGenre([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetTopFivePerGenreAsync(paging));

    /// <summary>Calculates the average review score for each genre.</summary>
    /// <remarks>Each review counts equally. A genre without reviews has a null average.</remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of genres ordered by descending average rating.</returns>
    [HttpGet("movies/average-ratings")]
    public async Task<ActionResult<PagedResult<GenreReportDTO>>> GetAverageRatings([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetAverageRatingsAsync(paging));

    /// <summary>Ranks actors by the number of movies they appear in.</summary>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of actors with at least one movie credit, highest count first.</returns>
    [HttpGet("actors/most-active")]
    public async Task<ActionResult<PagedResult<ActorReportDTO>>> GetMostActiveActors([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetMostActiveActorsAsync(paging));

    /// <summary>Finds the longest movie for each production country.</summary>
    /// <remarks>Movies without a country are excluded. For equal durations, the lower movie ID wins.</remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of movies ordered by country.</returns>
    [HttpGet("movies/longest-per-country")]
    public async Task<ActionResult<PagedResult<MovieReportDTO>>> GetLongestPerCountry([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetLongestPerCountryAsync(paging));

    /// <summary>Finds the movie with the most reviews.</summary>
    /// <remarks>Ties favor the lower movie ID.</remarks>
    /// <returns>The movie, its review count and its average rating.</returns>
    /// <response code="404">No movie has a review.</response>
    [HttpGet("movies/with-most-reviews")]
    public async Task<ActionResult<MovieReportDTO>> GetMovieWithMostReviews()
    {
        var movie = await services.Reports.GetMovieWithMostReviewsAsync();
        return movie is null
            ? Problem(statusCode: 404, title: ErrorMessages.ResourceNotFoundTitle, detail: ErrorMessages.NoReviewedMovies)
            : Ok(movie);
    }

    /// <summary>Ranks genres by movie count.</summary>
    /// <remarks>Popularity depends on the number of movies, regardless of ratings or review counts.</remarks>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of genres with the most common genres first.</returns>
    [HttpGet("genres/popular")]
    public async Task<ActionResult<PagedResult<GenreReportDTO>>> GetPopularGenres([FromQuery] PagingParameters paging) =>
        Ok(await services.Reports.GetPopularGenresAsync(paging));
}
