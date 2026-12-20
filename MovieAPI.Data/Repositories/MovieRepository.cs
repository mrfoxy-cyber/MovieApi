using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.Rules;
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
            PosterPath = row.PosterPath,
            DefaultMinimumAge = row.DefaultMinimumAge,
            AgeOverrides = _context.Set<MovieAgeOverride>().Where(a => a.MovieId == row.MovieId)
                .OrderBy(a => a.CountryCode)
                .Select(a => new CountryAge { CountryCode = a.CountryCode, MinimumAge = a.MinimumAge }).ToList(),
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
        /// Apply the requested person roles before paging. Each movie appears once even when
        /// the person has multiple credits or active reviews.
        /// </remarks>
        public async Task<PagedResult<MovieDTO>> GetFilteredAsync(string? genre, int? year, string? actor, string? title,
            PagingParameters paging, bool withActors = true, bool withReviews = true, bool withDetails = true,
            string? stageName = null, int? actorId = null, int? personId = null, string? search = null)
        {
            var query = QueryMovies(withDetails);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(movie => movie.Title.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(genre))
            {
                var name = genre.Trim();
                query = query.Where(movie => movie.Genre == name);
            }

            if (year is int releaseYear)
            {
                query = query.Where(movie => movie.Year == releaseYear);
            }

            if (personId is int person)
            {
                var reviewed = _context.ActiveReviews.Where(r => r.ReviewerId == person);
                if (withReviews)
                    query = query.Where(movie => reviewed.Any(r => r.MovieId == movie.Id));
                else if (!withActors)
                {
                    // When both collections are hidden, either role qualifies the movie.
                    query = query.Where(movie => reviewed.Any(r => r.MovieId == movie.Id) ||
                        _context.MovieMetadata.Any(m => m.Id == movie.Id && m.Actors.Any(a => a.Person.Id == person)));
                }
            }

            var castPersonId = withActors ? personId : null;
            if (castPersonId.HasValue || actorId.HasValue ||
                !string.IsNullOrWhiteSpace(actor) || !string.IsNullOrWhiteSpace(stageName))
            {
                var credits = _context.Actor.AsQueryable();
                if (castPersonId is int personKey)
                    credits = credits.Where(a => a.Person.Id == personKey);
                if (actorId is int id)
                    credits = credits.Where(a => a.Id == id);
                if (!string.IsNullOrWhiteSpace(stageName))
                {
                    var alias = stageName.Trim();
                    credits = credits.Where(a => a.StageName == alias);
                }
                if (!string.IsNullOrWhiteSpace(actor))
                {
                    var fullName = actor.Trim();
                    credits = credits.Where(a => a.Person.Name + " " + a.Person.LastName == fullName);
                }

                var matchingMovieIds = credits.SelectMany(a => a.Movies.Select(movie => movie.Id));
                query = query.Where(movie => matchingMovieIds.Contains(movie.Id));
            }

            if (!string.IsNullOrWhiteSpace(title))
            {
                var movieTitle = title.Trim();
                query = query.Where(movie => movie.Title == movieTitle);
            }

            var page = await query.OrderBy(movie => movie.Id).ToPagedResultAsync(paging);
            await LoadRelatedDataAsync(page.Items, withActors, withReviews, personId);
            return page;
        }

        /// <summary>Load only the cast alongside the summary for callers that have no use for individual reviews.</summary>
        public Task<MovieDTO?> GetWithActorsAsync(int id) =>
            GetDetailsAsync(id, withActors: true, withReviews: false);

        /// <summary>Read metadata and genre directly when the details view is unnecessary.</summary>
        private IQueryable<MovieDTO> QueryMovies(bool withDetails) =>
            withDetails ? MovieSummaries : _context.MovieMetadata.Select(movie => new MovieDTO
            {
                Id = movie.Id,
                Title = movie.Title,
                Year = movie.Year,
                Duration = movie.Duration,
                Country = movie.Country,
                PosterPath = movie.PosterPath,
                DefaultMinimumAge = movie.DefaultMinimumAge,
                AgeOverrides = movie.AgeOverrides.OrderBy(a => a.CountryCode)
                    .Select(a => new CountryAge { CountryCode = a.CountryCode, MinimumAge = a.MinimumAge }).ToList(),
                GenreId = movie.GenreId,
                Genre = movie.Genre.Name
            });

        /// <summary>Load details, cast and active reviews independently.</summary>
        public async Task<MovieDTO?> GetDetailsAsync(int id, bool withActors = true, bool withReviews = true,
            bool withDetails = true)
        {
            var result = await QueryMovies(withDetails).SingleOrDefaultAsync(movie => movie.Id == id);
            if (result is null) return null;

            await LoadRelatedDataAsync([result], withActors, withReviews);
            return result;
        }

        /// <summary>Fetch cast and active reviews separately for the selected IDs, then group both sets by movie.</summary>
        /// <remarks>
        /// Joining both collections would turn a film with four actors and five reviews into twenty rows.
        /// Two batched queries return nine related rows in that example and avoid a pair of queries per film.
        /// Outside a transaction the collections can reflect different moments if a writer commits between reads.
        /// </remarks>
        public async Task LoadRelatedDataAsync(IReadOnlyList<MovieDTO> movies, bool withActors = true,
            bool withReviews = true, int? personId = null)
        {
            if (movies.Count == 0 || (!withActors && !withReviews)) return;
            var movieIds = movies.Select(movie => movie.Id).ToArray();
            if (withActors) await LoadCastAsync(movies, movieIds, personId);
            if (withReviews) await LoadReviewsAsync(movies, movieIds, personId);
        }

        private async Task LoadCastAsync(IReadOnlyList<MovieDTO> movies, int[] movieIds, int? personId)
        {
            var cast = await (
                from movie in _context.MovieMetadata.AsNoTracking()
                where movieIds.Contains(movie.Id)
                from storedActor in movie.Actors
                where personId == null || storedActor.Person.Id == personId
                join actor in _context.ActorView on storedActor.Id equals actor.Id
                orderby movie.Id, actor.Id
                select new { MovieId = movie.Id, Actor = actor })
                .ToListAsync();

            var castByMovie = cast.ToLookup(item => item.MovieId, item => item.Actor);
            foreach (var movie in movies)
                movie.Actors = castByMovie[movie.Id].ToList();
        }

        private async Task LoadReviewsAsync(IReadOnlyList<MovieDTO> movies, int[] movieIds, int? personId)
        {
            var activeReviews = _context.ActiveReviews;
            if (personId is int authorId)
                activeReviews = activeReviews.Where(review => review.ReviewerId == authorId);

            var reviews = await (
                from movie in _context.MovieMetadata.AsNoTracking()
                where movieIds.Contains(movie.Id)
                from review in activeReviews.Where(review => review.MovieId == movie.Id)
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
            IQueryable<MovieMetadata> query = _context.MovieMetadata.Include(m => m.AgeOverrides);
            if (updateDetails) query = query.Include(m => m.Details).ThenInclude(d => d!.Budget);
            var metadata = await query.SingleOrDefaultAsync(m => m.Id == proposed.Id);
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
            metadata.DefaultMinimumAge = proposed.DefaultMinimumAge;
            ApplyAgeOverrides(metadata, proposed.AgeOverrides);
            metadata.GenreId = proposed.GenreId!.Value;
            if (hasDetails)
                ApplyDetails(metadata, proposed.Synopsis!, proposed.LanguageId!.Value,
                    proposed.BudgetAmount!.Value, proposed.CurrencyId!.Value);
        }

        // Keep existing keys. Only insert, update or remove the countries that actually changed.
        private static void ApplyAgeOverrides(MovieMetadata movie, IReadOnlyList<CountryAge> rules)
        {
            var remaining = rules.ToDictionary(rule => rule.CountryCode);
            foreach (var stored in movie.AgeOverrides.ToArray())
            {
                if (remaining.Remove(stored.CountryCode, out var rule)) stored.MinimumAge = rule.MinimumAge;
                else movie.AgeOverrides.Remove(stored);
            }
            foreach (var rule in remaining.Values)
                movie.AgeOverrides.Add(new MovieAgeOverride { CountryCode = rule.CountryCode, MinimumAge = rule.MinimumAge });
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
