using System;
using System.Collections.Generic;
using System.Text;

using MovieAPI.Core.DomainContracts;

namespace MovieAPI.Data.Repositories
{
    public class UnitOfWork : IUnitOfwork
    {
        private readonly MovieContext _context;

        public IMovieRepository Movies { get; }
        public IActorRepository Actors { get; }
        public IReviewRepository Reviews { get; }
        public IGenreRepository Genres { get; }
        public IPersonRepository Persons { get; }

        public UnitOfWork(MovieContext context)
        {
            _context = context;

            Movies = new MovieRepository(context);
            Actors = new ActorRepository(context);
            Reviews = new ReviewRepository(context);
            Genres = new GenreRepository(context);
            Persons = new PersonRepository(context);
        }

        public async Task<int> SaveChangesAsync()
        {
            return await _context.SaveChangesAsync();
        }
    }
}
