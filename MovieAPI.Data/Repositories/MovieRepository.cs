using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Data.Extensions;
using System.Net.NetworkInformation;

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
            return await _context.Movie.Include(movie => movie.Genre).SingleOrDefaultAsync(movie => movie.Id == id);
        }

        public async Task<Movie?> GetForCastAssignmentAsync(int id)
        {
            // Hold the movie lock until assignment commits so two requests cannot take the last place.
            return await _context.Movie
                .FromSql($"SELECT * FROM [Movie] WITH (UPDLOCK) WHERE [Id] = {id}")
                .AsSplitQuery()
                .Include(movie => movie.Genre)
                .Include(movie => movie.Actors)
                .SingleOrDefaultAsync();
        }

        async Task<bool> IMovieRepository.AnyAsync(int id)
        {
            return await _context.Movie.AnyAsync(m => m.Id == id);
        }

        public async Task<bool> AnyByGenreAsync(int genreId)
        {
            return await _context.Movie.AnyAsync(movie => movie.GenreId == genreId);
        }

        public async Task<PagedResult<Movie>> GetFilteredAsync(string? genre, int? year, string? actor, string? title, PagingParameters paging)
        {
            IQueryable<Movie> query = _context.Movie.AsNoTracking().Include(movie => movie.Genre);

            if (!string.IsNullOrWhiteSpace(genre))
            {
                var name = genre.Trim();
                query = query.Where(movie => movie.Genre.Name == name);
            }

            if (year is int releaseYear)
            {
                query = query.Where(movie => movie.Year == releaseYear);
            }

            if (!string.IsNullOrWhiteSpace(actor))
            {
                var name = actor.Trim();
                query = query.Where(movie => movie.Actors.Any(castMember =>
                    castMember.Person.Name + " " + castMember.Person.LastName == name));
            }

            if (!string.IsNullOrWhiteSpace(title))
            {
                var movieTitle = title.Trim();
                query = query.Where(movie => movie.Title == movieTitle);
            }

            return await query.OrderBy(movie => movie.Id)
                                .ToPagedResultAsync(paging);
        }

        public async Task<Movie?> GetWithActorsAsync(int id)
        {
            return await _context.Movie
                .AsNoTracking()
                .Include(movie => movie.Genre)
                .Include(movie => movie.Actors)
                .ThenInclude(actor => actor.Person)
                .SingleOrDefaultAsync(movie => movie.Id == id);
        }

        public async Task<Movie?> GetDetailsAsync(int id)
        {
            return await _context.Movie
                .AsNoTracking()
                .AsSplitQuery()
                .Include(movie => movie.Genre)
                .Include(movie => movie.Details)
                    .ThenInclude(details => details!.Language)
                .Include(movie => movie.Details)
                    .ThenInclude(details => details!.Budget)
                    .ThenInclude(budget => budget.Currency)
                .Include(movie => movie.Actors)
                    .ThenInclude(actor => actor.Person)
                .Include(movie => movie.Reviews)
                    .ThenInclude(review => review.Reviewer)
                .SingleOrDefaultAsync(movie => movie.Id == id);
        }

        public Task<Movie?> GetForUpdateAsync(int id) => _context.Movie
            .AsSplitQuery()
            .Include(movie => movie.Genre)
            .Include(movie => movie.Actors)
            .Include(movie => movie.Details).ThenInclude(details => details!.Language)
            .Include(movie => movie.Details).ThenInclude(details => details!.Budget).ThenInclude(budget => budget.Currency)
            .SingleOrDefaultAsync(movie => movie.Id == id);

        public Task<Languages?> GetLanguageAsync(int id) =>
            _context.Set<Languages>().SingleOrDefaultAsync(language => language.Id == id);

        public Task<Currencies?> GetCurrencyAsync(int id) =>
            _context.Set<Currencies>().SingleOrDefaultAsync(currency => currency.Id == id);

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
