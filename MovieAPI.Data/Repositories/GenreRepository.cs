using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;

using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;

namespace MovieAPI.Data.Repositories
{
    public class GenreRepository : IGenreRepository
    {
        private readonly MovieContext _context;
        public GenreRepository(MovieContext context)
        {
            _context = context;
        }
        async public Task AddGenreAsync(Genre genre)
        {
            await _context.Genre.AddAsync(genre);
        }

        async public Task<IEnumerable<Genre>> GetAllGenresAsync()
        {
            return await _context.Set<Genre>().ToListAsync();
        }

        async public Task<Genre?> GetGenreAsync(int genreId)
        {
            return await _context.Set<Genre>().FirstOrDefaultAsync(g => g.Id == genreId);
        }

        async public Task<Genre?> GetGenreByMovieIdAsync(int movieId)
        {
            return await _context.Movie
                            .Where(movie => movie.Id == movieId)
                            .Select(movie => movie.Genre)
                            .SingleOrDefaultAsync();
        }

        async public Task RemoveGenreAsync(int genreId)
        {
            var genre = await GetGenreAsync(genreId);
            if (genre != null)
            {
                _context.Genre.Remove(genre);
            }
        }

        async public Task<Genre?> GetGenreByNameAsync(string name)
        {
            return await _context.Genre.FirstOrDefaultAsync(g => g.Name == name);
        }

        async public Task<Genre?> GetGenreWithoutMoviesAsync()
        {
            return await _context.Genre
                .Where(genre => !_context.Movie.Any(m => m.GenreId == genre.Id))
                .SingleOrDefaultAsync();
        }
    }
}
