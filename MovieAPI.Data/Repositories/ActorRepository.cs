using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories
{
    public class ActorRepository : IActorRepository
    {
        private readonly MovieContext _context;

        public ActorRepository(MovieContext context)
        {
            _context = context;
        }

        void IActorRepository.StageActorAddition(Actor actor)
        {
            _context.Actor.Add(actor);
        }

        void IActorRepository.MarkActorForDeletion(Actor actor)
        {
            _context.Actor.Remove(actor);
        }

        void IActorRepository.StageActorAssignmentToMovie(Actor actor, Movie movie)
        {
            if (!actor.Movies.Any(assignedMovie => assignedMovie.Id == movie.Id))
            {
                actor.Movies.Add(movie);
            }
        }

        async Task<Actor?> IActorRepository.GetActorWithMoviesAsync(int actorId)
        {
            return await _context.Actor
                .AsNoTracking()
                .Include(actor => actor.Person)
                .Include(actor => actor.Movies)
                .SingleOrDefaultAsync(actor => actor.Id == actorId);
        }

        async Task<Actor?> IActorRepository.GetActorAsync(int actorId)
        {
            return await _context.Actor
                    .AsNoTracking()
                    .Include(actor => actor.Person)
                    .SingleOrDefaultAsync(actor => actor.Id == actorId);
        }

        async Task<IEnumerable<Actor>> IActorRepository.GetActorsWithoutMoviesAsync()
        {
            return await _context.Actor
                    .AsNoTracking()
                    .Include(actor => actor.Person)
                    .Where(actor => !actor.Movies.Any())
                    .ToListAsync();
        }

        async Task<Actor?> IActorRepository.GetActorByPersonIdAsync(int personId)
        {
            return await _context.Actor
                    .AsNoTracking()
                    .Include(actor => actor.Person)
                    .SingleOrDefaultAsync(actor => actor.Person.Id == personId);
        }

        async Task<IEnumerable<Actor>> IActorRepository.GetActorsByMovieIdAsync(int movieId)
        {
            return await _context.Actor
                    .AsNoTracking()
                    .Include(actor => actor.Person)
                    .Where(actor => actor.Movies.Any(m => m.Id == movieId))
                    .ToListAsync();
        }

        async Task<IEnumerable<Actor>> IActorRepository.GetAllActorsAsync()
        {
            return await _context.Actor
                    .AsNoTracking()
                    .Include(actor => actor.Person)
                    .ToListAsync();
        }

        public async Task<IEnumerable<Actor>> GetActorsByBirthYearAsync(int birthYear)
        {
            return await _context.Actor
                .AsNoTracking()
                .Include(actor => actor.Person)
                .Where(actor => actor.Person.BirthDate != default && actor.Person.BirthDate.Year == birthYear)
                .ToListAsync();
        }

        public async Task<IEnumerable<Actor>> GetActorsByMovieTitleAsync(string title)
        {
            return await _context.Actor
                .AsNoTracking()
                .Include(actor => actor.Person)
                .Where(actor => actor.Movies.Any(movie => movie.Title == title))
                .ToListAsync();
        }

        void IActorRepository.StageActorRemovalFromMovie(Actor actor, Movie movie)
        {
            var assignedMovie = actor.Movies.FirstOrDefault(
                assignedMovie => assignedMovie.Id == movie.Id);

            if (assignedMovie != null)
            {
                actor.Movies.Remove(assignedMovie);
            }
        }

        async Task<Actor?> IActorRepository.GetActorForVerificationAsync(int actorId)
        {
            return await _context.Actor
                .AsNoTracking()
                .Include(actor => actor.Person)
                .SingleOrDefaultAsync(actor => actor.Id == actorId);
        }
    }
}
