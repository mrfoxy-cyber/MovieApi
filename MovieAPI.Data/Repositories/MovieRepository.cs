using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Data.Extensions;

using MovieAPI.Core.Errors;
using MovieAPI.Core.Validation;

namespace MovieAPI.Data.Repositories
{
    public class MovieRepository : IMovieRepository
    {
        private readonly MovieContext _context;

        public MovieRepository(MovieContext context)
        {
            _context = context;
        }

        public async Task<MovieDTO?> GetForCastAssignmentAsync(int id)
        {
            // Hold the movie lock until assignment commits so two requests cannot take the last place.
            var metadata = await _context.MovieMetadata
                .FromSql($"SELECT * FROM [MovieMetadata] WITH (UPDLOCK) WHERE [Id] = {id}")
                .AsSplitQuery()
                .Include(movie => movie.Genre)
                .Include(movie => movie.Actors)
                .SingleOrDefaultAsync();
            return metadata is null ? null : await GetDetailsAsync(id);
        }

        async Task<bool> IMovieRepository.AnyAsync(int id)
        {
            return await _context.MovieMetadata.AnyAsync(m => m.Id == id);
        }

        internal IQueryable<MovieDTO> MovieSummaries => _context.MovieDetailsView.Select(row => new MovieDTO
        {
            Id = row.MovieId,
            Title = row.Title,
            Year = row.Year,
            Duration = row.Duration,
            Country = row.Country,
            GenreId = row.GenreId,
            Genre = row.GenreName,
            Synopsis = row.Synopsis,
            LanguageId = row.LanguageId,
            Language = row.LanguageName,
            BudgetAmount = row.BudgetAmount,
            CurrencyId = row.CurrencyId,
            Currency = row.CurrencyName
        });

        public Task<MovieDTO?> GetSummaryAsync(int id) =>
            MovieSummaries.SingleOrDefaultAsync(movie => movie.Id == id);

        public async Task<PagedResult<MovieSummaryDTO>> GetFilteredAsync(string? genre, int? year, string? actor, string? title, PagingParameters paging)
        {
            var query = MovieSummaries;

            if (!string.IsNullOrWhiteSpace(genre))
            {
                var name = genre.Trim();
                query = query.Where(movie => movie.Genre == name);
            }

            if (year is int releaseYear)
            {
                query = query.Where(movie => movie.Year == releaseYear);
            }

            if (!string.IsNullOrWhiteSpace(actor))
            {
                var name = actor.Trim();
                var matchingMovieIds = _context.Actor
                    .Where(castMember => castMember.Person.Name + " " + castMember.Person.LastName == name)
                    .SelectMany(castMember => castMember.Movies.Select(movie => movie.Id));
                query = query.Where(movie => matchingMovieIds.Contains(movie.Id));
            }

            if (!string.IsNullOrWhiteSpace(title))
            {
                var movieTitle = title.Trim();
                query = query.Where(movie => movie.Title == movieTitle);
            }

            return await query.Select(movie => new MovieSummaryDTO
                                {
                                    Id = movie.Id,
                                    Title = movie.Title,
                                    Year = movie.Year,
                                    Duration = movie.Duration,
                                    Country = movie.Country,
                                    GenreId = movie.GenreId,
                                    Genre = movie.Genre,
                                    Synopsis = movie.Synopsis,
                                    LanguageId = movie.LanguageId,
                                    Language = movie.Language,
                                    BudgetAmount = movie.BudgetAmount,
                                    CurrencyId = movie.CurrencyId,
                                    Currency = movie.Currency
                                })
                                .OrderBy(movie => movie.Id)
                                .ToPagedResultAsync(paging);
        }

        public async Task<MovieDTO?> GetWithActorsAsync(int id)
        {
            var summary = await GetSummaryAsync(id);
            if (summary is null) return null;
            summary.Actors = await GetCastAsync(id);
            return summary;
        }

        private Task<List<ActorDTO>> GetCastAsync(int id) => _context.ActorView
            .Where(actor => _context.Actor.Any(stored => stored.Id == actor.Id &&
                stored.Movies.Any(movie => movie.Id == id)))
            .OrderBy(actor => actor.Id)
            .ToListAsync();

        public async Task<MovieDTO?> GetDetailsAsync(int id)
        {
            var result = await GetSummaryAsync(id);
            if (result is null) return null;

            await LoadRelatedDataAsync([result]);
            return result;
        }

        internal async Task LoadRelatedDataAsync(IReadOnlyList<MovieDTO> movies)
        {
            if (movies.Count == 0) return;
            var movieIds = movies.Select(movie => movie.Id).ToArray();

            // Load the selected movies' relations in two batches, rather than querying once per movie.
            var cast = await (
                from movie in _context.MovieMetadata.AsNoTracking()
                where movieIds.Contains(movie.Id)
                from storedActor in movie.Actors
                join actor in _context.ActorView on storedActor.Id equals actor.Id
                orderby movie.Id, actor.Id
                select new { MovieId = movie.Id, Actor = actor })
                .ToListAsync();

            var reviews = await (
                from movie in _context.MovieMetadata.AsNoTracking()
                where movieIds.Contains(movie.Id)
                from review in _context.ActiveReviews.Where(review => review.MovieId == movie.Id)
                    .Select(ReviewRepository.Projection)
                orderby movie.Id, review.Id
                select new { MovieId = movie.Id, Review = review })
                .ToListAsync();

            var castByMovie = cast.ToLookup(item => item.MovieId, item => item.Actor);
            var reviewsByMovie = reviews.ToLookup(item => item.MovieId, item => item.Review);
            foreach (var movie in movies)
            {
                movie.Actors = castByMovie[movie.Id].ToList();
                movie.Reviews = reviewsByMovie[movie.Id].ToList();
            }
        }

        public Task<Func<MovieDTO>> StageInsertAsync(MovieDTO proposed)
        {
            var metadata = new MovieMetadata { Title = proposed.Title };
            ApplyFields(metadata, proposed, updateDetails: true);
            _context.MovieMetadata.Add(metadata);
            // The interceptor invokes this after EF has assigned the generated ID.
            return Task.FromResult<Func<MovieDTO>>(() =>
            {
                proposed.Id = metadata.Id;
                return proposed;
            });
        }

        public async Task StageUpdateAsync(MovieDTO proposed, bool updateDetails = true)
        {
            // Metadata-only writes never assign the details or budget, even when the read DTO contains them.
            var metadata = updateDetails
                ? await GetWithDetailsForUpdateAsync(proposed.Id)
                : await _context.MovieMetadata.FindAsync(proposed.Id);
            if (metadata is null) throw new InvalidOperationException(ErrorMessages.MovieDisappearedDuringTransaction);
            ApplyFields(metadata, proposed, updateDetails);
        }

        private static void ApplyFields(MovieMetadata metadata, MovieDTO proposed, bool updateDetails)
        {
            // Check the nullable DTO fields before mutating a tracked movie.
            if (proposed.GenreId is not int genreId)
                throw new BusinessRuleValidationException(ErrorMessages.GenreIdRequired, nameof(proposed.GenreId));
            var hasDetails = updateDetails && MovieFieldRules.HasDetails(proposed);
            if (hasDetails && MovieFieldRules.ValidateDetails(proposed) is { } error)
                throw new BusinessRuleValidationException(error.Message, error.Field);

            metadata.Title = proposed.Title;
            metadata.Year = proposed.Year;
            metadata.Duration = proposed.Duration;
            metadata.Country = proposed.Country;
            metadata.GenreId = genreId;
            if (hasDetails)
                ApplyDetails(metadata, proposed.Synopsis!, proposed.LanguageId!.Value,
                    proposed.BudgetAmount!.Value, proposed.CurrencyId!.Value);
        }

        public async Task<bool> StagePutDetailsAsync(int id, MovieDetailsUpdateDTO request)
        {
            var metadata = await GetWithDetailsForUpdateAsync(id)
                ?? throw new InvalidOperationException(ErrorMessages.MovieDisappearedDuringTransaction);
            var created = metadata.Details is null;
            ApplyDetails(metadata, request.Synopsis, request.LanguageId, request.BudgetAmount, request.CurrencyId);
            return created;
        }

        private static void ApplyDetails(MovieMetadata metadata, string synopsis, int languageId,
            decimal amount, int currencyId)
        {
            var budget = metadata.Details?.Budget ?? new Budget();
            budget.Amount = amount;
            budget.CurrencyId = currencyId;
            if (metadata.Details is null)
                metadata.Details = new MovieDetails
                {
                    Synopsis = synopsis, LanguageId = languageId,
                    Language = null!, Budget = budget
                };
            else
            {
                metadata.Details.Synopsis = synopsis;
                metadata.Details.LanguageId = languageId;
            }
        }

        public async Task<bool> StageDeleteDetailsAsync(int id)
        {
            var details = await _context.Set<MovieDetails>().Include(d => d.Budget)
                .SingleOrDefaultAsync(d => d.MovieId == id);
            if (details is null) return false;
            _context.Remove(details);
            _context.Remove(details.Budget);
            return true;
        }

        private Task<MovieMetadata?> GetWithDetailsForUpdateAsync(int id) => _context.MovieMetadata
            .Include(m => m.Details).ThenInclude(d => d!.Budget)
            .SingleOrDefaultAsync(m => m.Id == id);

        public async Task<bool> StageDeleteAsync(int id)
        {
            var metadata = await GetForUpdateAsync(id);
            if (metadata is null) return false;
            if (metadata.Details is { } details) _context.Remove(details.Budget);
            _context.MovieMetadata.Remove(metadata);
            return true;
        }

        private Task<MovieMetadata?> GetForUpdateAsync(int id) => _context.MovieMetadata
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

    }
}
