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

        [HttpPost]
        public async Task<ActionResult<ActorDTO>> CreateActor(ActorWriteDTO actorWriteDto)
        {
            var actor = await _services.Actors.CreateActorAsync(actorWriteDto);
            return CreatedAtAction(nameof(GetActors), new { id = actor.Id }, actor);
        }
    }
}