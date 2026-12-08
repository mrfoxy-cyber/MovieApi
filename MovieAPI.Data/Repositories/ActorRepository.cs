using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace MovieAPI.Data.Repositories
{
    public class ActorRepository: IActorRepository
    {
        private readonly MovieContext _context;

        public ActorRepository(MovieContext context)
        {
            _context = context;
        }

        void IActorRepository.AddActor(Actor actor)
        {
            _context.Actor.Add(actor);
        }

        void IActorRepository.RemoveActor(Actor actor)
        {
            _context.Actor.Remove(actor);
        }

        async Task IActorRepository.AssignActorToMovieAsync(int movieId, int actorId)
        {
            var actor = await _context.Actor
                .Include(a => a.Movies)
                .SingleOrDefaultAsync(a => a.Id == actorId);

            if (actor != null)
            {
                var movie = await _context.Movie.FindAsync(movieId);
                if (movie != null)
                {
                    if (!actor.Movies.Any(m => m.Id == movieId))
                    {
                        actor.Movies.Add(movie);
                    }
                }
            }
        }

        async Task<Actor?> IActorRepository.GetActorAsync(int actorId)
        {
            return await _context.Actor
                    .Include(actor => actor.Person)
                    .SingleOrDefaultAsync(actor => actor.Id == actorId);
        }

        async Task<IEnumerable<Actor>> IActorRepository.GetActorsWithoutMoviesAsync()
        {
            return await _context.Actor
                    .Include(actor => actor.Person)
                    .Where(actor => !actor.Movies.Any())
                    .ToListAsync();
        }

        async Task<Actor?> IActorRepository.GetActorByPersonIdAsync(int personId)
        {
            return await _context.Actor
                    .Include(actor => actor.Person)
                    .SingleOrDefaultAsync(actor => actor.PersonId == personId);
        }

        async Task<IEnumerable<Actor>> IActorRepository.GetActorsByMovieIdAsync(int movieId)
        {
            return await _context.Actor
                    .Include(actor => actor.Person)
                    .Where(actor => actor.Movies.Any(m => m.Id == movieId))
                    .ToListAsync();
        }

        async Task<IEnumerable<Actor>> IActorRepository.GetAllActorsAsync()
        {
            return await _context.Actor
                    .Include(actor => actor.Person)
                    .ToListAsync();
        }

        async Task IActorRepository.RemoveActorFromMovieAsync(int movieId, int actorId)
        {
            var actor = await _context.Actor
                     .Include(actor => actor.Movies)
                     .SingleOrDefaultAsync(actor => actor.Id == actorId);

            if (actor != null)
            {
                var movie = await _context.Movie.FindAsync(movieId);
                if (movie != null)
                {
                    actor.Movies.Remove(movie);
                }
            }
        }
    }
}
