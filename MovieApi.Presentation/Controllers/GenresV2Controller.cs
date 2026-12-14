using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/genres")]
public class GenresV2Controller(IServiceManager services) : ServiceControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<GenreDTO>>> GetGenres([FromQuery] PagingParameters pagingParameters)
    {
        return Ok(await services.Genres.GetAllGenresAsync(pagingParameters));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<GenreDTO>> GetGenreById(int id)
    {
        var genre = await services.Genres.GetGenreByIdAsync(id);
        if (genre is null) return NotFound();
        return Ok(genre);
    }

    [HttpPost]
    public async Task<ActionResult<GenreDTO>> CreateGenre(GenreWriteDTO request)
    {
        var result = await services.Genres.CreateGenreAsync(request);
        if (!result.IsSuccess) return ToErrorResult(result);

        return CreatedAtAction(nameof(GetGenreById), new { id = result.Value!.Id }, result.Value);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateGenre(int id, GenreWriteDTO request)
    {
        var result = await services.Genres.UpdateGenreAsync(id, request);
        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteGenre(int id)
    {
        var result = await services.Genres.DeleteGenreAsync(id);
        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }
}
