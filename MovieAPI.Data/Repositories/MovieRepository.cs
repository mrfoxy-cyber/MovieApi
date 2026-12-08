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

        async Task<IEnumerable<Movie>> IMovieRepository.GetAllAsync()
        {
            return await _context.Movie.ToListAsync();
        }

        async Task<Movie?> IMovieRepository.GetAsync(int id)
        {
            return await _context.Movie.FindAsync(id);
        }

        async Task<bool> IMovieRepository.AnyAsync(int id)
        {
            return await _context.Movie.AnyAsync(m => m.Id == id);
        }

        void IMovieRepository.StageMovieAddition(Movie movie)
        {
            _context.Movie.Add(movie);
        }

        void IMovieRepository.StageMovieUpdate(Movie movie)
        {
            _context.Movie.Update(movie);
        }

        void IMovieRepository.MarkMovieForDeletion(Movie movie)
        {
            _context.Movie.Remove(movie);
        }
    }
}
