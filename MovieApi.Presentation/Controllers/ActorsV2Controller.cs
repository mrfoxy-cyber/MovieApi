using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Presentation.Responses;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Presentation.Controllers
{
    /// <summary>An actor can appear only once per movie. Documentaries allow 10 actors by default. Actors with movie credits cannot be deleted.</summary>
    [ApiController]
    [ApiVersion("2.0")]
    [Route("api/v{version:apiVersion}/actors")]
    public class ActorsV2Controller(IServiceManager services) : ServiceControllerBase
    {
        /// <summary>Lists actors and their personal details.</summary>
        /// <param name="paging">Page number (default 1) and page size (default 10, maximum 100).</param>
        /// <response code="200">A page of actors ordered by actor ID.</response>
        /// <response code="400">A paging parameter is invalid.</response>
        [HttpGet]
        [ProducesResponseType<PagedResult<ActorDTO>>(StatusCodes.Status200OK)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<PagedResult<ActorDTO>>> GetActors(
            [FromQuery] PagingParameters paging)
        {

            var actors = await services.Actors.GetAllActorsAsync(paging);

            return Ok(actors);
        }

        /// <summary>Creates an actor and a linked person.</summary>
        /// <param name="request">First and last names, with an optional stage name and birth date.</param>
        /// <response code="201">The created actor with the assigned actor ID. The Location header links to the new actor.</response>
        /// <response code="400">The actor details are invalid.</response>
        /// <response code="415">The request body has an unsupported media type.</response>
        [HttpPost("Create")]
        [ProducesResponseType<ActorDTO>(StatusCodes.Status201Created)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
        public async Task<ActionResult<ActorDTO>> CreateActor(ActorCreateDTO request)
        {
            var result = await services.Actors.CreateActorAsync(request);
            if (!result.IsSuccess) return ToErrorResult(result);
            var actor = result.Value!;
            return CreatedAtAction(nameof(GetActorById),
                                    new { id = actor.Id },
                                    actor);
        }

        /// <summary>Gets an actor by ID.</summary>
        /// <param name="id">The actor ID.</param>
        /// <response code="200">The actor’s stage name and personal details.</response>
        /// <response code="404">No actor has this ID.</response>
        [HttpGet("{id:int}")]
        [ProducesResponseType<ActorDTO>(StatusCodes.Status200OK)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ActorDTO>> GetActorById(int id)
        {
            var actor = await services.Actors.GetActorByIdAsync(id);

            if (actor is null)
            {
                return NotFound();
            }

            return Ok(actor);
        }

        /// <summary>Updates an actor’s stage name and personal details.</summary>
        /// <param name="id">The actor ID.</param>
        /// <param name="request">The replacement stage name, first name, last name and birth date.</param>
        /// <response code="200">A confirmation and the updated actor ID.</response>
        /// <response code="400">The actor details are invalid.</response>
        /// <response code="404">No actor has this ID.</response>
        /// <response code="415">The request body has an unsupported media type.</response>
        [TypeFilter<WriteTargetFilter>(Order = int.MinValue)]
        [HttpPut("{id:int}")]
        [ProducesResponseType<ActorChangeResponse>(StatusCodes.Status200OK)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
        public async Task<IActionResult> PutActor(int id, ActorUpdateDTO request)
        {
            var actor = await services.Actors.UpdateActorAsync(id, request);

            if (actor is null)
            {
                return NotFound();
            }

            return Ok(new ActorChangeResponse("Actor updated successfully.", actor.Id));
        }

        /// <summary>Deletes an actor who has no movie credits.</summary>
        /// <param name="id">The actor ID.</param>
        /// <response code="200">A confirmation and the deleted actor ID.</response>
        /// <response code="404">No actor has this ID.</response>
        /// <response code="409">The actor is still assigned to at least one movie.</response>
        [HttpDelete("{id:int}")]
        [ProducesResponseType<ActorChangeResponse>(StatusCodes.Status200OK)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> DeleteActor(int id)
        {
            var result = await services.Actors.DeleteActorAsync(id);

            return result switch
            {
                DeleteActorResult.NotFound => NotFound(),
                DeleteActorResult.HasMovies => Problem(
                    statusCode: 409,
                    title: ApiMessages.ActorCannotBeDeletedTitle,
                    detail: ErrorMessages.ActorHasMovies(id)),
                DeleteActorResult.Deleted => Ok(new ActorChangeResponse("Actor deleted successfully.", id)),
                _ => throw new InvalidOperationException(ApiMessages.UnknownActorDeletionResult)
            };
        }

        /// <summary>Adds an existing actor to a movie’s cast.</summary>
        /// <param name="movieId">The movie ID.</param>
        /// <param name="actorId">The actor ID.</param>
        /// <response code="204">The actor was added to the cast. No response body.</response>
        /// <response code="404">The movie or actor does not exist.</response>
        /// <response code="409">The actor is already in the cast or the documentary has reached its configured cast limit.</response>
        [HttpPost("/api/v{version:apiVersion}/movies/{movieId:int}/actors/{actorId:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> AddActorToMovie(int movieId, int actorId)
        {
            var result = await services.Actors.AddActorToMovieAsync(movieId, actorId);
            return result.IsSuccess ? NoContent() : ToErrorResult(result);
        }
    }
}
