using Asp.Versioning;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Manages movies in V2 and provides a compact movie lookup in V3.</summary>
[ApiController]
[ApiVersion("2.0")]
[ApiVersion("3.0")]
[Route("api/v{version:apiVersion}/movies")]
public class MoviesV2Controller(IServiceManager services) : ServiceControllerBase
{
    /// <summary>Lists movies that match all supplied filters.</summary>
    /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
    /// <param name="genre">Genre name.</param>
    /// <param name="year">Release year.</param>
    /// <param name="actor">Actor's first and last name, for example Alex Rivera.</param>
    /// <param name="title">Exact movie title.</param>
    /// <response code="200">A page of movie summaries ordered by ID, without actors or reviews.</response>
    /// <response code="400">A filter or paging parameter is invalid.</response>
    [HttpGet]
    [MapToApiVersion("2.0")]
    [ProducesResponseType<PagedResult<MovieSummaryDTO>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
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

    /// <summary>Gets a movie with its cast and reviews.</summary>
    /// <param name="id">The movie ID.</param>
    /// <param name="withActors">V2 includes the cast whether this flag is true or false.</param>
    /// <response code="200">The full V2 movie, including its release year as <c>year</c>.</response>
    /// <response code="400">The withActors parameter must be true or false.</response>
    /// <response code="404">No movie has this ID.</response>
    [HttpGet("{id:int}")]
    [MapToApiVersion("2.0")]
    [ProducesResponseType<MovieDTO>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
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

    /// <summary>Gets a movie’s ID, title and release year.</summary>
    /// <remarks>Use V2 for the full movie, including actors and reviews. V2 calls the release year <c>year</c>.</remarks>
    /// <param name="id">The movie ID.</param>
    /// <response code="200">A compact V3 movie with <c>id</c>, <c>title</c> and <c>releaseYear</c>.</response>
    /// <response code="404">No movie has this ID.</response>
    [HttpGet("{id:int}")]
    [MapToApiVersion("3.0")]
    [ProducesResponseType<MovieV3DTO>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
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

    /// <summary>Gets the full movie through the V2 details route.</summary>
    /// <param name="id">The movie ID.</param>
    /// <response code="200">The same movie, cast and reviews as the V2 lookup by ID.</response>
    /// <response code="404">No movie has this ID.</response>
    [HttpGet("{id:int}/details")]
    [MapToApiVersion("2.0")]
    [ProducesResponseType<MovieDTO>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieDTO>> GetMovieDetails(int id)
    {
        var movie = await services.Movies.GetMovieDetailsAsync(id);
        if (movie is null) return NotFound();
        return Ok(movie);
    }

    /// <summary>Creates a movie with a unique title.</summary>
    /// <remarks>If you supply both genre fields, they must match. To include details, supply synopsis, languageId, budgetAmount and currencyId together.</remarks>
    /// <param name="request">Movie fields and an existing genre identified by ID, name or both.</param>
    /// <response code="201">The created movie with its assigned ID. The Location header links to the new movie.</response>
    /// <response code="400">The movie fields or genre are invalid.</response>
    /// <response code="409">Another movie already has this title.</response>
    /// <response code="415">The request body has an unsupported media type.</response>
    [HttpPost]
    [MapToApiVersion("2.0")]
    [ProducesResponseType<MovieDTO>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<MovieDTO>> CreateMovie(MovieCreateDTO request)
    {
        var result = await services.Movies.CreateMovieAsync(request);
        if (!result.IsSuccess) return ToErrorResult(result);

        return CreatedAtAction(nameof(GetMovie), new { id = result.Value!.Id }, result.Value);
    }

    /// <summary>Replaces a movie’s editable fields.</summary>
    /// <remarks>Actors and reviews are preserved. Configured cast and budget limits apply to documentaries. The minimum budget applies to every genre.</remarks>
    /// <param name="id">The movie ID.</param>
    /// <param name="request">The replacement movie fields. Omitting all four detail fields removes the existing details.</param>
    /// <response code="204">The movie was updated. No response body.</response>
    /// <response code="400">The movie fields or documentary limits are invalid.</response>
    /// <response code="404">No movie has this ID.</response>
    /// <response code="409">Another movie already has this title.</response>
    /// <response code="415">The request body has an unsupported media type.</response>
    [HttpPut("{id:int}")]
    [MapToApiVersion("2.0")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateMovie(int id, MovieUpdateDTO request)
    {
        var result = await services.Movies.UpdateMovieAsync(id, request);
        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }

    /// <summary>Replaces selected movie fields using JSON Patch.</summary>
    /// <remarks>Send <c>application/json-patch+json</c>. Supported paths: /title, /year, /duration, /country, /genreId, /genre, /synopsis, /languageId, /budgetAmount and /currencyId.</remarks>
    /// <param name="id">The movie ID.</param>
    /// <param name="patchDocument">An array of replace operations, for example <c>[{"op":"replace","path":"/year","value":2026}]</c>.</param>
    /// <response code="200">A confirmation, the distinct paths supplied and the resulting movie.</response>
    /// <response code="400">An operation, path or resulting movie is invalid.</response>
    /// <response code="404">No movie has this ID.</response>
    /// <response code="409">Another movie already has this title.</response>
    /// <response code="415">The request does not use a supported JSON Patch media type.</response>
    [HttpPatch("{id:int}")]
    [MapToApiVersion("2.0")]
    [Consumes("application/json-patch+json")]
    [ProducesResponseType<MoviePatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> PatchMovie(int id, [FromBody] JsonPatchDocument<MovieDTO> patchDocument)
    {
        var result = await services.Movies.PatchMovieAsync(id, patchDocument);
        if (!result.IsSuccess) return ToErrorResult(result);

        var fields = patchDocument.Operations.Select(operation => operation.path!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return Ok(new MoviePatchResponse(
            fields.Length == 0 ? "No changes requested." : "Movie updated.",
            fields, result.Value!));
    }

    /// <summary>Deletes a movie.</summary>
    /// <param name="id">The movie ID.</param>
    /// <response code="204">The movie was deleted. No response body.</response>
    /// <response code="404">No movie has this ID.</response>
    [HttpDelete("{id:int}")]
    [MapToApiVersion("2.0")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteMovie(int id)
    {
        return await services.Movies.DeleteMovieAsync(id) ? NoContent() : NotFound();
    }
}
