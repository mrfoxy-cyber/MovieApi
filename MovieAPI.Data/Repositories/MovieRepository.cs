using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Data.Extensions;

namespace MovieAPI.Data.Repositories
{
    /// <summary>Reads movies through the SQL view and stages edits against the tables that own each field.</summary>
    /// <remarks>
    /// The view joins metadata to its genre and uses left joins for optional details. A film can appear in
    /// the catalog before it has a synopsis or budget. Keeping cast and reviews out of the view gives each
    /// movie one row for paging and reporting. Loading the cast and reviews takes two additional queries.
    /// </remarks>
    public class MovieRepository : IMovieRepository
    {
        private readonly MovieContext _context;
        private readonly IValidationService _validation;

        public MovieRepository(MovieContext context, IValidationService validation)
        {
            _context = context;
            _validation = validation;
        }

        /// <summary>Take an update lock on the movie before checking its current cast.</summary>
        /// <remarks>
        /// Two requests might both see the last free place on a documentary. Under the service transaction,
        /// the second assignment waits until the first finishes. The SQL Server lock hint trades concurrency
        /// on that movie for a stable decision. The validator still checks all credits in the pending save.
        /// </remarks>
        public Task<bool?> GetForCastAssignmentAsync(int movieId, int actorId) =>
            _context.MovieMetadata
                .FromSql($"SELECT * FROM [MovieMetadata] WITH (UPDLOCK) WHERE [Id] = {movieId}")
                .Select(m => (bool?)m.Actors.Any(a => a.Id == actorId))
                .SingleOrDefaultAsync();

        async Task<bool> IMovieRepository.AnyAsync(int id)
        {
            return await _context.MovieMetadata.AnyAsync(m => m.Id == id);
        }

        /// <summary>Keep the view projection queryable so callers can add filters, aggregates and paging before SQL executes.</summary>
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

        /// <summary>Read the scalar fields first so a missing movie needs no cast or review queries.</summary>
        public Task<MovieDTO?> GetSummaryAsync(int id) =>
            MovieSummaries.SingleOrDefaultAsync(movie => movie.Id == id);

        public Task<int> CountActiveReviewsAsync(int id) =>
            _context.ActiveReviews.CountAsync(review => review.MovieId == id);

        /// <summary>Combine the requested filters before counting and paging in movie ID order.</summary>
        /// <remarks>
        /// The actor filter matches the person's full name. A subquery selects matching movie IDs so a film
        /// appears once even when two cast members share that name. The result contains only summaries,
        /// so a larger cast does not increase the number of objects sent to the client.
        /// </remarks>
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

        /// <summary>Load only the cast alongside the summary for callers that have no use for individual reviews.</summary>
        public Task<MovieDTO?> GetWithActorsAsync(int id) =>
            GetDetailsAsync(id, withActors: true, withReviews: false);

        private Task<List<ActorDTO>> GetCastAsync(int id) => _context.ActorView
            .Where(actor => _context.Actor.Any(stored => stored.Id == actor.Id &&
                stored.Movies.Any(movie => movie.Id == id)))
            .OrderBy(actor => actor.Id)
            .ToListAsync();

        /// <summary>Read metadata and genre directly when the details view is unnecessary.</summary>
        private Task<MovieDTO?> GetMetadataAsync(int id) =>
            _context.MovieMetadata.Where(movie => movie.Id == id)
                .Select(movie => new MovieDTO
                {
                    Id = movie.Id,
                    Title = movie.Title,
                    Year = movie.Year,
                    Duration = movie.Duration,
                    Country = movie.Country,
                    GenreId = movie.GenreId,
                    Genre = movie.Genre.Name
                })
                .SingleOrDefaultAsync();

        /// <summary>Load details, cast and active reviews independently.</summary>
        public async Task<MovieDTO?> GetDetailsAsync(int id, bool withActors = true, bool withReviews = true,
            bool withDetails = true)
        {
            var result = withDetails ? await GetSummaryAsync(id) : await GetMetadataAsync(id);
            if (result is null) return null;

            if (withActors) result.Actors = await GetCastAsync(id);
            if (withReviews) await LoadReviewsAsync([result], [id]);
            return result;
        }

        /// <summary>Fetch cast and active reviews separately for the selected IDs, then group both sets by movie.</summary>
        /// <remarks>
        /// Joining both collections would turn a film with four actors and five reviews into twenty rows.
        /// Two batched queries return nine related rows in that example and avoid a pair of queries per film.
        /// Outside a transaction the collections can reflect different moments if a writer commits between reads.
        /// </remarks>
        public async Task LoadRelatedDataAsync(IReadOnlyList<MovieDTO> movies)
        {
            if (movies.Count == 0) return;
            var movieIds = movies.Select(movie => movie.Id).ToArray();

            var cast = await (
                from movie in _context.MovieMetadata.AsNoTracking()
                where movieIds.Contains(movie.Id)
                from storedActor in movie.Actors
                join actor in _context.ActorView on storedActor.Id equals actor.Id
                orderby movie.Id, actor.Id
                select new { MovieId = movie.Id, Actor = actor })
                .ToListAsync();

            var castByMovie = cast.ToLookup(item => item.MovieId, item => item.Actor);
            foreach (var movie in movies)
                movie.Actors = castByMovie[movie.Id].ToList();

            await LoadReviewsAsync(movies, movieIds);
        }

        private async Task LoadReviewsAsync(IReadOnlyList<MovieDTO> movies, int[] movieIds)
        {
            var reviews = await (
                from movie in _context.MovieMetadata.AsNoTracking()
                where movieIds.Contains(movie.Id)
                from review in _context.ActiveReviews.Where(review => review.MovieId == movie.Id)
                    .Select(ReviewRepository.Projection)
                orderby movie.Id, review.Id
                select new { MovieId = movie.Id, Review = review })
                .ToListAsync();

            var reviewsByMovie = reviews.ToLookup(item => item.MovieId, item => item.Review);
            foreach (var movie in movies)
                movie.Reviews = reviewsByMovie[movie.Id].ToList();
        }

        /// <summary>Stage metadata and any supplied details as one graph so a failed budget check also prevents creation of the film.</summary>
        /// <returns>A callback that reads the assigned movie ID after EF saves the graph.</returns>
        public Func<int> StageInsert(IMovieWrite proposed)
        {
            var metadata = new MovieMetadata { Title = proposed.Title };
            ApplyFields(metadata, proposed, updateDetails: true);
            _context.MovieMetadata.Add(metadata);
            return () => metadata.Id;
        }

        /// <summary>Use the requested scope of the edit to decide which entities EF must track.</summary>
        /// <remarks>
        /// A copy of a movie can contain its old synopsis and budget even when only the title changed.
        /// Passing <c>updateDetails: false</c> keeps those values out of the write. A PATCH that explicitly
        /// edits details loads the existing rows so metadata and budget can change in one save.
        /// </remarks>
        public async Task StageUpdateAsync(IMovieWrite proposed, bool updateDetails = true)
        {
            var metadata = updateDetails
                ? await GetWithDetailsForUpdateAsync(proposed.Id)
                : await _context.MovieMetadata.FindAsync(proposed.Id);
            if (metadata is null) throw new InvalidOperationException(ErrorMessages.MovieDisappearedDuringTransaction);
            ApplyFields(metadata, proposed, updateDetails);
        }

        /// <summary>Check the genre key and any requested detail fields before assigning values to a tracked movie.</summary>
        /// <remarks>Validating first keeps a rejected input from leaving a partial edit in the shared change tracker.</remarks>
        private void ApplyFields(MovieMetadata metadata, IMovieWrite proposed, bool updateDetails)
        {
            _validation.ValidateMovieWrite(proposed, updateDetails, out var hasDetails).ThrowIfAny();

            metadata.Title = proposed.Title;
            metadata.Year = proposed.Year;
            metadata.Duration = proposed.Duration;
            metadata.Country = proposed.Country;
            metadata.GenreId = proposed.GenreId!.Value;
            if (hasDetails)
                ApplyDetails(metadata, proposed.Synopsis!, proposed.LanguageId!.Value,
                    proposed.BudgetAmount!.Value, proposed.CurrencyId!.Value);
        }

        /// <summary>Load the current details and budget together so a replacement can reuse both keys.</summary>
        /// <returns>True when this creates the first details row. False indicates a successful replacement.</returns>
        public async Task<bool> StagePutDetailsAsync(int id, MovieDetailsWrite request)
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

        /// <summary>Remove the details and their dedicated budget together while preserving the movie, its credits and its reviews.</summary>
        /// <remarks>The details row holds the budget foreign key. Deleting that row alone would leave an unreferenced budget.</remarks>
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

        /// <summary>Stage the film and any dedicated budget for deletion. Removing a movie's credits leaves the actors available to other films.</summary>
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
