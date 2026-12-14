using Asp.Versioning;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

[ApiController]
[ApiVersion("2.0")]
[ApiVersion("3.0")]
[Route("api/v{version:apiVersion}/movies")]
public class MoviesV2Controller(IServiceManager services) : ServiceControllerBase
{
    [HttpGet]
    [MapToApiVersion("2.0")]
    public async Task<ActionResult<PagedResult<MovieSummaryDTO>>> GetMovies(
        [FromQuery] PagingParameters paging,
        [FromQuery] string? genre = null,
        [FromQuery] int? year = null,
        [FromQuery] string? actor = null,
        [FromQuery] string? title = null)
    {
        var result = await services.Movies.GetMoviesAsync(genre, year, actor, title, paging);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [MapToApiVersion("2.0")]
    public async Task<IActionResult> GetMovie(int id, [FromQuery] bool withActors = false)
    {
        if (withActors)
        {
            var movieWithActors = await services.Movies.GetMovieWithActorsAsync(id);
            return movieWithActors is null ? NotFound() : Ok(movieWithActors);
        }

        var movie = await services.Movies.GetMovieByIdAsync(id);
        return movie is null ? NotFound() : Ok(movie);
    }

    [HttpGet("{id:int}")]
    [MapToApiVersion("3.0")]
    public async Task<ActionResult<MovieV3DTO>> GetMovieV3(int id)
    {
        var movie = await services.Movies.GetMovieByIdAsync(id);
        if (movie is null) return NotFound();

        return Ok(new MovieV3DTO
        {
            Id = movie.Id,
            Title = movie.Title,
            ReleaseYear = movie.Year
        });
    }

    [HttpGet("{id:int}/details")]
    [MapToApiVersion("2.0")]
    public async Task<ActionResult<MovieDTO>> GetMovieDetails(int id)
    {
        var movie = await services.Movies.GetMovieDetailsAsync(id);
        if (movie is null) return NotFound();
        return Ok(movie);
    }

    [HttpPost]
    [MapToApiVersion("2.0")]
    public async Task<ActionResult<MovieDTO>> CreateMovie(MovieCreateDTO request)
    {
        var result = await services.Movies.CreateMovieAsync(request);
        if (!result.IsSuccess) return ToErrorResult(result);

        return CreatedAtAction(nameof(GetMovie), new { id = result.Value!.Id }, result.Value);
    }

    [HttpPut("{id:int}")]
    [MapToApiVersion("2.0")]
    public async Task<IActionResult> UpdateMovie(int id, MovieUpdateDTO request)
    {
        var result = await services.Movies.UpdateMovieAsync(id, request);
        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }

    [HttpPatch("{id:int}")]
    [MapToApiVersion("2.0")]
    [Consumes("application/json-patch+json")]
    public async Task<IActionResult> PatchMovie(int id, [FromBody] JsonPatchDocument<MovieDTO> patchDocument)
    {
        var result = await services.Movies.PatchMovieAsync(id, patchDocument);
        if (!result.IsSuccess) return ToErrorResult(result);

        return Ok(new
        {
            Message = patchDocument.Operations.Count == 0 ? "No changes requested." : "Movie updated.",
            PatchedFields = patchDocument.Operations.Select(operation => operation.path).Distinct(StringComparer.OrdinalIgnoreCase),
            Movie = result.Value
        });
    }

    [HttpDelete("{id:int}")]
    [MapToApiVersion("2.0")]
    public async Task<IActionResult> DeleteMovie(int id)
    {
        return await services.Movies.DeleteMovieAsync(id) ? NoContent() : NotFound();
    }
}
