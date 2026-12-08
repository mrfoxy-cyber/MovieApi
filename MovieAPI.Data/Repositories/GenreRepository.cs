using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;

using Microsoft.EntityFrameworkCore;

namespace MovieAPI.Data.Repositories
{
    public class GenreRepository : IGenreRepository
    {
        private readonly MovieContext _context;
        public GenreRepository(MovieContext context)
        {
            _context = context;
        }
        void IGenreRepository.StageGenreAddition(Genre genre)
        {
            _context.Genre.Add(genre);
        }

        async Task<IEnumerable<Genre>> IGenreRepository.GetAllGenresAsync()
        {
            return await _context.Set<Genre>().ToListAsync();
        }

        async Task<Genre?> IGenreRepository.GetGenreAsync(int genreId)
        {
            return await _context.Set<Genre>().FirstOrDefaultAsync(g => g.Id == genreId);
        }

        async Task<Genre?> IGenreRepository.GetGenreByMovieIdAsync(int movieId)
        {
            return await _context.Movie
                            .Where(movie => movie.Id == movieId)
                            .Select(movie => movie.Genre)
                            .SingleOrDefaultAsync();
        }

        void IGenreRepository.MarkGenreForDeletion(Genre genre)
        {
            _context.Genre.Remove(genre);
        }

        async Task<Genre?> IGenreRepository.GetGenreByNameAsync(string name)
        {
            return await _context.Genre.FirstOrDefaultAsync(g => g.Name == name);
        }

        async Task<IEnumerable<Genre>> IGenreRepository.GetGenresWithoutMoviesAsync()
        {
            return await _context.Genre
                .Where(genre => !_context.Movie.Any(m => m.GenreId == genre.Id))
                .ToListAsync();
        }
    }
}
