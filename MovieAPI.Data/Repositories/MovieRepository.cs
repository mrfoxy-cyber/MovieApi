using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories
{
    public class MovieRepository : IMovieRepository
    {
        private readonly MovieContext _context;

        public MovieRepository(MovieContext context)
        {
            _context = context;
        }

        public async Task<IEnumerable<Movie>> GetAllAsync()
        {
            return await _context.Movie.ToListAsync();
        }

        public async Task<Movie?> GetAsync(int id)
        {
            return await _context.Movie.FindAsync(id);
        }

        public async Task<bool> AnyAsync(int id)
        {
            return await _context.Movie.AnyAsync(m => m.Id == id);
        }

        public void Add(Movie movie)
        {
            _context.Movie.Add(movie);
        }

        public void Update(Movie movie)
        {
            _context.Movie.Update(movie);
        }

        public void Remove(Movie movie)
        {
            _context.Movie.Remove(movie);
        }
    }
}
