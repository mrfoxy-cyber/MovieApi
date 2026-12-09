using Microsoft.AspNetCore.Mvc;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DTOs;

namespace MovieAPI.Presentation.Controllers
{
    [ApiController]
    [Route("api/v2/actors")]
    public class ActorsV2Controller : ControllerBase
    {
        private readonly IServiceManager _services;

        public ActorsV2Controller(IServiceManager services)
        {
            _services = services;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<ActorDTO>>> GetActors()
        {
            var actors = await _services.Actors.GetAllActorsAsync();

            return Ok(actors);
        }

        [HttpPost("Create")]
        public async Task<ActionResult<ActorDTO>> CreateActor(ActorWriteDTO actorWriteDto)
        {
            var actor = await _services.Actors.CreateActorAsync(actorWriteDto);
            return CreatedAtAction(nameof(GetActorById),
                                    new { id = actor.Id },
                                    actor);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<ActorDTO>> GetActorById(int id)
        {
            var actor = await _services.Actors.GetActorByIdAsync(id);

            if (actor is null)
            {
                return NotFound();
            }

            return Ok(actor);
        }

        // PUT /api/v2/actors/5 updates actor 5's stage name and personal details.
        [HttpPut("{id:int}")]
        public async Task<IActionResult> PutActor(int id, ActorWriteDTO request)
        {
            var actor = await _services.Actors.UpdateActorAsync(id, request);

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
    }
}
