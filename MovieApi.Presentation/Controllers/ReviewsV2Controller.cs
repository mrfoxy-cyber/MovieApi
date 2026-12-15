using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Lists, creates and deletes movie reviews.</summary>
[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/reviews")]
public class ReviewsV2Controller(IServiceManager services) : ServiceControllerBase
{
    /// <summary>Lists reviews across all movies.</summary>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of reviews ordered by review ID.</returns>
    [HttpGet]
    public async Task<ActionResult<PagedResult<ReviewDTO>>> GetAllReviews([FromQuery] PagingParameters paging)
    {
        return Ok(await services.Reviews.GetAllReviewsAsync(paging));
    }

    /// <summary>Gets a review by ID.</summary>
    /// <param name="id">The review ID.</param>
    /// <returns>The review with the reviewer’s name, rating and comment.</returns>
    /// <response code="404">No review has this ID.</response>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ReviewDTO>> GetReviewById(int id)
    {
        var review = await services.Reviews.GetReviewByIdAsync(id);
        if (review is null) return NotFound();
        return Ok(review);
    }

    /// <summary>Lists reviews for one movie.</summary>
    /// <param name="movieId">The movie ID.</param>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of reviews, which is empty if the movie has no reviews.</returns>
    /// <response code="404">No movie has this ID.</response>
    [HttpGet("/api/v{version:apiVersion}/movies/{movieId:int}/reviews")]
    public async Task<ActionResult<PagedResult<ReviewDTO>>> GetReviews(int movieId, [FromQuery] PagingParameters paging)
    {
        var result = await services.Reviews.GetReviewsByMovieIdAsync(movieId, paging);
        if (!result.IsSuccess) return ToErrorResult(result);
        return Ok(result.Value);
    }

    /// <summary>Adds a review to a movie.</summary>
    /// <param name="movieId">The movie ID.</param>
    /// <param name="request">An existing person’s ID as reviewerId, a rating from 1 to 5 and an optional comment.</param>
    /// <returns>The created review with its assigned ID.</returns>
    /// <response code="201">The Location header links to the new review.</response>
    /// <response code="400">The reviewer does not exist or the review is invalid.</response>
    /// <response code="404">No movie has this ID.</response>
    /// <response code="409">The movie already has 10 reviews.</response>
    [HttpPost("/api/v{version:apiVersion}/movies/{movieId:int}/reviews")]
    public async Task<ActionResult<ReviewDTO>> CreateReview(int movieId, ReviewCreateDTO request)
    {
        var result = await services.Reviews.CreateReviewAsync(movieId, request);
        if (!result.IsSuccess) return ToErrorResult(result);

        return CreatedAtAction(nameof(GetReviewById), new { id = result.Value!.Id }, result.Value);
    }

    /// <summary>Deletes a review.</summary>
    /// <param name="id">The review ID.</param>
    /// <returns>No content on success.</returns>
    /// <response code="404">No review has this ID.</response>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteReview(int id)
    {
        return await services.Reviews.DeleteReviewAsync(id) ? NoContent() : NotFound();
    }
}
