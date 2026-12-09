using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;

namespace MovieAPI.Presentation.Controllers;

[ApiController]
[Route("api/v2/reviews")]
public class ReviewsV2Controller(IServiceManager services) : ServiceControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ReviewDTO>>> GetAllReviews()
    {
        return Ok(await services.Reviews.GetAllReviewsAsync());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ReviewDTO>> GetReviewById(int id)
    {
        var review = await services.Reviews.GetReviewByIdAsync(id);
        if (review is null) return NotFound();
        return Ok(review);
    }

    [HttpGet("/api/v2/movies/{movieId:int}/reviews")]
    public async Task<ActionResult<IEnumerable<ReviewDTO>>> GetReviews(int movieId)
    {
        var result = await services.Reviews.GetReviewsByMovieIdAsync(movieId);
        if (!result.IsSuccess) return ToErrorResult(result);
        return Ok(result.Value);
    }

    [HttpPost("/api/v2/movies/{movieId:int}/reviews")]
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
