using Asp.Versioning;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Presentation.Responses;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Titles must be unique. Movie PUT preserves details. PATCH only replaces existing fields. Use PUT on the details route to add missing details.</summary>
/// <remarks>V3 is read-only. Lookup by ID returns only id, title and releaseYear. Use V2 for lists, full details and writes.</remarks>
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
    [ProducesResponseType<MovieV3Response>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieV3Response>> GetMovieV3(int id)
    {
        var movie = await services.Movies.GetMovieByIdAsync(id);
        if (movie is null) return NotFound();

        return Ok(new MovieV3Response
        {
            Id = movie.Id,
            Title = movie.Title,
            ReleaseYear = movie.Year
        });
    }

    /// <summary>Gets the movie, its optional details, cast and reviews.</summary>
    /// <param name="id">The movie ID.</param>
    /// <response code="200">Separate movie and details objects. Details are null until supplied.</response>
    /// <response code="404">No movie has this ID.</response>
    [HttpGet("{id:int}/details")]
    [MapToApiVersion("2.0")]
    [ProducesResponseType<MovieDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieDetailResponse>> GetMovieDetails(int id)
    {
        var movie = await services.Movies.GetMovieByIdAsync(id);
        if (movie is null) return NotFound();
        return Ok(MovieDetailResponse.From(movie));
    }

    /// <summary>Creates or replaces only the movie details and budget.</summary>
    /// <param name="id">The existing movie ID.</param>
    /// <param name="request">Supply the synopsis, language ID, budget amount and currency ID together.</param>
    /// <response code="201">Details were created. Location links to the details view.</response>
    /// <response code="204">Existing details were replaced.</response>
    /// <response code="400">The details, references or budget are invalid.</response>
    /// <response code="404">No movie has this ID.</response>
    /// <response code="415">The request body has an unsupported media type.</response>
    [HttpPut("{id:int}/details")]
    [MapToApiVersion("2.0")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> PutMovieDetails(int id, MovieDetailsUpdateDTO request)
    {
        var result = await services.Movies.PutMovieDetailsAsync(id, request);
        if (!result.IsSuccess) return ToErrorResult(result);
        return result.Value ? CreatedAtAction(nameof(GetMovieDetails), new { id }, null) : NoContent();
    }

    /// <summary>Removes the details and budget while keeping the movie, cast and reviews.</summary>
    /// <param name="id">The movie ID.</param>
    /// <response code="204">The details and budget were deleted.</response>
    /// <response code="404">The movie or its details do not exist.</response>
    [HttpDelete("{id:int}/details")]
    [MapToApiVersion("2.0")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteMovieDetails(int id) =>
        await services.Movies.DeleteMovieDetailsAsync(id) ? NoContent() : NotFound();

    /// <summary>Creates a movie with a unique title.</summary>
    /// <remarks>You can add details later with PUT /api/v2/movies/{id}/details. If you supply both genre fields, they must identify the same genre.</remarks>
    /// <param name="request">**Required** fields are title, year, duration (seconds) and either genreId or genre.
    /// **Optional** fields include country and the details group. Supply synopsis, languageId, budgetAmount and currencyId together or omit all four.</param>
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

    /// <summary>Replaces movie metadata and preserves the details, budget, cast and reviews.</summary>
    /// <remarks>Use PUT or DELETE on the details route to replace or remove details. A genre change must respect the existing budget and cast.</remarks>
    /// <param name="id">The movie ID.</param>
    /// <param name="request">**Required** fields are title, year, duration (seconds) and either genreId or genre. The country field is **optional**. Omitting it clears the current country.</param>
    /// <response code="204">The movie was updated. X-Review-Limit-Notice reports any reviews archived or restored after a year correction.</response>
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
        if (!result.IsSuccess) return ToErrorResult(result);
        if (result.Value?.ReviewLimitNotice is { } notice)
            Response.Headers["X-Review-Limit-Notice"] = notice;
        return NoContent();
    }

    /// <summary>Replaces selected movie fields using JSON Patch.</summary>
    /// <remarks>Send <c>application/json-patch+json</c>. Use /movie/title, /movie/year, /movie/duration, /movie/country, /movie/genreId or /movie/genre.
    /// For existing details, use /details/synopsis, /details/languageId, /details/budgetAmount or /details/currencyId.
    /// Flat paths such as /year and /budgetAmount follow the same rules.
    /// If details are null, create them first with PUT /api/v2/movies/{id}/details.
    /// Any attempt to patch missing details rejects the entire request.</remarks>
    /// <param name="id">The movie ID.</param>
    /// <param name="patchDocument">An array of replace operations. The year example works with or without details.</param>
    /// <response code="200">A confirmation, the paths supplied and the resulting movie. reviewLimitNotice reports any reviews archived or restored after a year correction.</response>
    /// <response code="400">An operation, path or resulting movie is invalid, or the requested details do not exist.</response>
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
        var result = await services.Movies.PatchMovieAsync(id, MoviePatchMapper.Map(patchDocument));
        if (result is { Error: ServiceError.Validation, Field: nameof(MovieDetailResponse.Details) })
        {
            ModelState.AddModelError(result.Field, $"This movie has no details yet. Create them first with PUT /api/v2/movies/{id}/details.");
            return ValidationProblem(ModelState);
        }
        if (!result.IsSuccess) return ToErrorResult(result);

        var fields = patchDocument.Operations.Select(operation => operation.path!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return Ok(new MoviePatchResponse(fields, MovieDetailResponse.From(result.Value!)));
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
