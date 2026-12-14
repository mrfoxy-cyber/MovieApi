using Microsoft.AspNetCore.Mvc;
using Asp.Versioning;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Presentation.Controllers
{
    [ApiController]
    [ApiVersion("2.0")]
    [Route("api/v{version:apiVersion}/actors")]
    public class ActorsV2Controller(IServiceManager services) : ServiceControllerBase
    {
        [HttpGet]
        public async Task<ActionResult<PagedResult<ActorDTO>>> GetActors(
            [FromQuery] PagingParameters paging)
        {

            var actors = await services.Actors.GetAllActorsAsync(paging);

            return Ok(actors);
        }

        [HttpPost("Create")]
        public async Task<ActionResult<ActorDTO>> CreateActor(ActorDTO request)
        {
            var result = await services.Actors.CreateActorAsync(request);
            if (!result.IsSuccess) return ToErrorResult(result);
            var actor = result.Value!;
            return CreatedAtAction(nameof(GetActorById),
                                    new { id = actor.Id },
                                    actor);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<ActorDTO>> GetActorById(int id)
        {
            var actor = await services.Actors.GetActorByIdAsync(id);

            if (actor is null)
            {
                return NotFound();
            }

            return Ok(actor);
        }

        // PUT /api/v2/actors/5 updates actor 5's stage name and personal details.
        [HttpPut("{id:int}")]
        public async Task<IActionResult> PutActor(int id, ActorDTO request)
        {
            var actor = await services.Actors.UpdateActorAsync(id, request);

            if (actor is null)
            {
                return NotFound();
            }

            return Ok(new
            {
                message = "Actor updated successfully.",
                actorId = actor.Id
            });
        }

        // DELETE /api/v2/actors/5 deletes an actor that has no movie associations.
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteActor(int id)
        {
            var result = await services.Actors.DeleteActorAsync(id);

            return result switch
            {
                DeleteActorResult.NotFound => NotFound(),
                DeleteActorResult.HasMovies => Problem(
                    statusCode: 409,
                    title: ErrorMessages.ActorCannotBeDeletedTitle,
                    detail: ErrorMessages.ActorHasMovies(id)),
                DeleteActorResult.Deleted => Ok(new
                {
                    message = "Actor deleted successfully.",
                    actorId = id
                }),
                _ => throw new InvalidOperationException(ErrorMessages.UnknownActorDeletionResult)
            };
        }

        [HttpPost("/api/v{version:apiVersion}/movies/{movieId:int}/actors/{actorId:int}")]
        public async Task<IActionResult> AddActorToMovie(int movieId, int actorId)
        {
            var result = await services.Actors.AddActorToMovieAsync(movieId, actorId);
            return result.IsSuccess ? NoContent() : ToErrorResult(result);
        }
    }
}
