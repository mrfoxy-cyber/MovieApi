using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using Microsoft.AspNetCore.Http;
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
    /// <summary>Lists active reviews across all movies.</summary>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of reviews ordered by review ID.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    [HttpGet]
    [ProducesResponseType<PagedResult<ReviewDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ReviewDTO>>> GetAllReviews([FromQuery] PagingParameters paging)
    {
        return Ok(await services.Reviews.GetAllReviewsAsync(paging));
    }

    /// <summary>Gets an active review by ID.</summary>
    /// <param name="id">The review ID.</param>
    /// <response code="200">The review with the reviewer’s name, rating and comment.</response>
    /// <response code="404">The review is archived or does not exist.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType<ReviewDTO>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewDTO>> GetReviewById(int id)
    {
        var review = await services.Reviews.GetReviewByIdAsync(id);
        if (review is null) return NotFound();
        return Ok(review);
    }

    /// <summary>Lists active reviews for one movie.</summary>
    /// <param name="movieId">The movie ID.</param>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of reviews, which is empty if the movie has no reviews.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    /// <response code="404">No movie has this ID.</response>
    [HttpGet("/api/v{version:apiVersion}/movies/{movieId:int}/reviews")]
    [ProducesResponseType<PagedResult<ReviewDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<ReviewDTO>>> GetReviews(int movieId, [FromQuery] PagingParameters paging)
    {
        var result = await services.Reviews.GetReviewsByMovieIdAsync(movieId, paging);
        if (!result.IsSuccess) return ToErrorResult(result);
        return Ok(result.Value);
    }

    /// <summary>Adds a review to a movie.</summary>
    /// <remarks>Defaults are 10 active reviews, or 5 for movies older than 20 years by release year.
    /// The limits and age threshold are configurable. New reviews archive the oldest reviews as needed.
    /// Archived ratings still count in reports.</remarks>
    /// <param name="movieId">The movie ID.</param>
    /// <param name="request">An existing person’s ID as reviewerId, a rating from 1 to 5 and an optional comment.</param>
    /// <response code="201">The created review with its assigned ID. The Location header links to the new review.</response>
    /// <response code="400">The reviewer does not exist or the review is invalid.</response>
    /// <response code="404">No movie has this ID.</response>
    /// <response code="415">The request body has an unsupported media type.</response>
    [HttpPost("/api/v{version:apiVersion}/movies/{movieId:int}/reviews")]
    [ProducesResponseType<ReviewDTO>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<ReviewDTO>> CreateReview(int movieId, ReviewCreateDTO request)
    {
        var result = await services.Reviews.CreateReviewAsync(movieId, request);
        if (!result.IsSuccess) return ToErrorResult(result);

        return CreatedAtAction(nameof(GetReviewById), new { id = result.Value!.Id }, result.Value);
    }

    /// <summary>Permanently deletes an active or archived review and removes its rating from reports.</summary>
    /// <remarks>Deleting an active review makes the newest eligible archived review visible again, if one exists.</remarks>
    /// <param name="id">The review ID.</param>
    /// <response code="204">The review was deleted. No response body.</response>
    /// <response code="404">No review has this ID.</response>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteReview(int id)
    {
        return await services.Reviews.DeleteReviewAsync(id) ? NoContent() : NotFound();
    }
}
