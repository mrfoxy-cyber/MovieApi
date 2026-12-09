using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;

namespace MovieAPI.Presentation.Controllers;

[ApiController]
[Route("api/v2/genres")]
public class GenresV2Controller(IServiceManager services) : ServiceControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<GenreDTO>>> GetGenres()
    {
        return Ok(await services.Genres.GetAllGenresAsync());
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
