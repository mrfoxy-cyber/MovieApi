using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;

namespace MovieAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ActorsController(MovieContext context): ControllerBase
    {
        // Both repositories share the injected context. Unit of Work will group them later.
        private readonly IActorRepository _actorRepository = new ActorRepository(context);
        private readonly IMovieRepository _movieRepository = new MovieRepository(context);

        // GET /api/actors

        [HttpGet]
        public async Task<ActionResult<IEnumerable<ActorDTO>>> GetActors()
        {
            var query = context.Actor.AsNoTracking();

            query = query.Include(actor => actor.Person);

            var actors = await query.Select(actor => new ActorDTO
            {
                Id = actor.Id,
                Name = actor.Person.Name,
                LastName = actor.Person.LastName,
                BirthYear = actor.Person.BirthDate == default
                    ? null
                    : actor.Person.BirthDate.Year
            }).ToListAsync();

            return Ok(actors);
        }

        // GET /api/actors/{id}

        // GET /api/actors/5 returns the actor with ID 5.
        [HttpGet("{id:int}")]
        public async Task<ActionResult<ActorDTO>> GetActorById(int id)
        {
            var actor = await context.Actor
                .AsNoTracking()
                .Where(actor => actor.Id == id)
                .Select(actor => new ActorDTO
                {
                    Id = actor.Id,
                    Name = actor.Person.Name,
                    LastName = actor.Person.LastName,
                    BirthYear = actor.Person.BirthDate == default
                        ? null
                        : actor.Person.BirthDate.Year
                })
                .SingleOrDefaultAsync();

            if (actor is null)
            {
                return NotFound();
            }

            return Ok(actor);
        }

        // POST /api/actors creates an actor and returns the new actor's URL.
        [HttpPost]
        public async Task<ActionResult<ActorDTO>> PostActor(ActorWriteDTO request)
        {
            var actor = new Actor
            {
                Person = new Person
                {
                    Name = request.Name,
                    LastName = request.LastName,
                    BirthDate = request.BirthDate ?? default
                }
            };

            _actorRepository.StageActorAddition(actor);
            await context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetActorById), new { id = actor.Id }, new ActorDTO
            {
                Id = actor.Id,
                Name = actor.Person.Name,
                LastName = actor.Person.LastName,
                BirthYear = request.BirthDate?.Year
            });
        }

        // PUT /api/actors/5 updates actor 5's personal details.
        [HttpPut("{id:int}")]
        public async Task<IActionResult> PutActor(int id, ActorWriteDTO request)
        {
            var actor = await _actorRepository.GetActorAsync(id);

            if (actor is null)
            {
                return NotFound();
            }

            actor.Person.Name = request.Name;
            actor.Person.LastName = request.LastName;
            actor.Person.BirthDate = request.BirthDate ?? default;

            await context.SaveChangesAsync();
            return Ok(new
            {
                message = "Actor updated successfully.",
                actorId = actor.Id
            });
        }

        // POST /api/movies/5/actors/2 adds actor 2 to movie 5's cast.
        [HttpPost("/api/movies/{movieId:int}/actors/{actorId:int}")]
        public async Task<IActionResult> AddActorToMovie(int movieId, int actorId)
        {
            var movie = await _movieRepository.GetAsync(movieId);

            if (movie is null)
            {
                return NotFound();
            }

            var actor = await _actorRepository.GetActorWithMoviesAsync(actorId);

            if (actor is null)
            {
                return NotFound();
            }

            if (actor.Movies.Any(assignedMovie => assignedMovie.Id == movieId))
            {
                return NoContent();
            }

            _actorRepository.StageActorAssignmentToMovie(actor, movie);
            await context.SaveChangesAsync();

            return NoContent();
        }
    }    
}
