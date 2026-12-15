using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Lists, creates, renames and deletes movie genres.</summary>
[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/genres")]
public class GenresV2Controller(IServiceManager services) : ServiceControllerBase
{
    /// <summary>Lists movie genres.</summary>
    /// <param name="pagingParameters">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <returns>A page of genres ordered by genre ID.</returns>
    [HttpGet]
    public async Task<ActionResult<PagedResult<GenreDTO>>> GetGenres([FromQuery] PagingParameters pagingParameters)
    {
        return Ok(await services.Genres.GetAllGenresAsync(pagingParameters));
    }

    /// <summary>Gets a genre by ID.</summary>
    /// <param name="id">The genre ID.</param>
    /// <returns>The genre ID and name.</returns>
    /// <response code="404">No genre has this ID.</response>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<GenreDTO>> GetGenreById(int id)
    {
        var genre = await services.Genres.GetGenreByIdAsync(id);
        if (genre is null) return NotFound();
        return Ok(genre);
    }

    /// <summary>Creates a movie genre.</summary>
    /// <param name="request">The name of the new genre.</param>
    /// <returns>The created genre with its assigned ID.</returns>
    /// <response code="201">The Location header links to the new genre.</response>
    /// <response code="400">A nonblank genre name is required.</response>
    [HttpPost]
    public async Task<ActionResult<GenreDTO>> CreateGenre(GenreWriteDTO request)
    {
        var result = await services.Genres.CreateGenreAsync(request);
        if (!result.IsSuccess) return ToErrorResult(result);

        return CreatedAtAction(nameof(GetGenreById), new { id = result.Value!.Id }, result.Value);
    }

    /// <summary>Renames a genre.</summary>
    /// <param name="id">The genre ID.</param>
    /// <param name="request">The new genre name.</param>
    /// <returns>No content on success.</returns>
    /// <response code="400">A nonblank genre name is required.</response>
    /// <response code="404">No genre has this ID.</response>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateGenre(int id, GenreWriteDTO request)
    {
        var result = await services.Genres.UpdateGenreAsync(id, request);
        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }

    /// <summary>Deletes a genre that no movie uses.</summary>
    /// <param name="id">The genre ID.</param>
    /// <returns>No content on success.</returns>
    /// <response code="404">No genre has this ID.</response>
    /// <response code="409">At least one movie still uses this genre.</response>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteGenre(int id)
    {
        var result = await services.Genres.DeleteGenreAsync(id);
        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }
}
