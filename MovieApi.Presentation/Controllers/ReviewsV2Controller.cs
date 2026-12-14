using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/reviews")]
public class ReviewsV2Controller(IServiceManager services) : ServiceControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<ReviewDTO>>> GetAllReviews([FromQuery] PagingParameters paging)
    {
        return Ok(await services.Reviews.GetAllReviewsAsync(paging));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ReviewDTO>> GetReviewById(int id)
    {
        var review = await services.Reviews.GetReviewByIdAsync(id);
        if (review is null) return NotFound();
        return Ok(review);
    }

    [HttpGet("/api/v{version:apiVersion}/movies/{movieId:int}/reviews")]
    public async Task<ActionResult<PagedResult<ReviewDTO>>> GetReviews(int movieId, [FromQuery] PagingParameters paging)
    {
        var result = await services.Reviews.GetReviewsByMovieIdAsync(movieId, paging);
        if (!result.IsSuccess) return ToErrorResult(result);
        return Ok(result.Value);
    }

    [HttpPost("/api/v{version:apiVersion}/movies/{movieId:int}/reviews")]
    public async Task<ActionResult<ReviewDTO>> CreateReview(int movieId, ReviewCreateDTO request)
    {
        var result = await services.Reviews.CreateReviewAsync(movieId, request);
        if (!result.IsSuccess) return ToErrorResult(result);

        return CreatedAtAction(nameof(GetReviewById), new { id = result.Value!.Id }, result.Value);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteReview(int id)
    {
        return await services.Reviews.DeleteReviewAsync(id) ? NoContent() : NotFound();
    }
}
