using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Reassign movies before deleting their genre. Renaming a genre to Documentary checks every affected movie’s cast and budget.</summary>
[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/genres")]
public class GenresV2Controller(IServiceManager services, ILogger<GenresV2Controller> logger) : ServiceControllerBase
{
    /// <summary>Lists movie genres.</summary>
    /// <param name="pagingParameters">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <response code="200">A page of genres ordered by genre ID.</response>
    /// <response code="400">A paging parameter is invalid.</response>
    [HttpGet]
    [ProducesResponseType<PagedResult<GenreDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<GenreDTO>>> GetGenres([FromQuery] PagingParameters pagingParameters)
    {
        logger.LogDebug("Fetching genres on page {Page} with page size {PageSize}", pagingParameters.Page, pagingParameters.PageSize);
        return Ok(await services.Genres.GetAllGenresAsync(pagingParameters));
    }

    /// <summary>Gets a genre by ID.</summary>
    /// <param name="id">The genre ID.</param>
    /// <response code="200">The genre ID and name.</response>
    /// <response code="404">No genre has this ID.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType<GenreDTO>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GenreDTO>> GetGenreById(int id)
    {
        var genre = await services.Genres.GetGenreByIdAsync(id);
        logger.LogDebug("Lookup for genre {GenreId} completed. Found: {Found}", id, genre is not null);
        if (genre is null) return NotFound();
        return Ok(genre);
    }

    /// <summary>Creates a movie genre.</summary>
    /// <param name="request">The name of the new genre.</param>
    /// <response code="201">The created genre with its assigned ID. The Location header links to the new genre.</response>
    /// <response code="400">A nonblank genre name is required.</response>
    /// <response code="415">The request body has an unsupported media type.</response>
    [HttpPost]
    [ProducesResponseType<GenreDTO>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<GenreDTO>> CreateGenre(GenreCreateDTO request)
    {
        var result = await services.Genres.CreateGenreAsync(request);
        if (!result.IsSuccess) return ToErrorResult(result);

        logger.LogInformation("Created genre {GenreId}", result.Value!.Id);
        return CreatedAtAction(nameof(GetGenreById), new { id = result.Value!.Id }, result.Value);
    }

    /// <summary>Renames a genre.</summary>
    /// <param name="id">The genre ID.</param>
    /// <param name="request">The new genre name.</param>
    /// <response code="204">The genre was renamed. No response body.</response>
    /// <response code="400">A nonblank genre name is required.</response>
    /// <response code="404">No genre has this ID.</response>
    /// <response code="409">The new genre would violate a documentary limit.</response>
    /// <response code="415">The request body has an unsupported media type.</response>
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [TypeFilter<WriteTargetFilter>(Order = int.MinValue)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateGenre(int id, GenreUpdateDTO request)
    {
        var result = await services.Genres.UpdateGenreAsync(id, request);
        if (result.IsSuccess) logger.LogInformation("Updated genre {GenreId}", id);
        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }

    /// <summary>Deletes a genre that no movie uses.</summary>
    /// <param name="id">The genre ID.</param>
    /// <response code="204">The genre was deleted. No response body.</response>
    /// <response code="404">No genre has this ID.</response>
    /// <response code="409">At least one movie still uses this genre.</response>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteGenre(int id)
    {
        var result = await services.Genres.DeleteGenreAsync(id);
        if (result.IsSuccess) logger.LogInformation("Deleted genre {GenreId}", id);
        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }
}
