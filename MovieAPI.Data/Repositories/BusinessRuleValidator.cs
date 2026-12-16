using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

internal sealed record SavePlan(ReviewRefreshPlan Reviews, BusinessRuleSettings? StoredSettings);

/// <summary>Checks the combined effect of one save while the transaction holds the reads stable.</summary>
internal sealed partial class BusinessRuleValidator(MovieContext context)
{
    public Task<BusinessRuleSettings> GetSettingsAsync(CancellationToken cancellationToken = default) =>
        context.Set<BusinessRuleSettings>().AsNoTracking().SingleAsync(s => s.Id == 1, cancellationToken);

    public async Task<SavePlan> ValidateAsync(EntityEntry[] entries)
    {
        var changes = new PendingChanges();

        // Collect the entire save first. A genre, a budget and a cast can all change together.
        foreach (var entry in entries)
        {
            ValidateTextLengths(entry);
            switch (entry.Entity)
            {
                case MovieMetadata movie: // BR-001 titles, BR-005 cast, BR-006 budget
                    ValidateMovieFields(entry, movie);
                    changes.Movies.Add(entry);
                    break;

                case MovieDetails details: // BR-004 one details row, BR-007 budget ownership
                    RequireText(entry, nameof(details.Synopsis), details.Synopsis, ErrorMessages.SynopsisRequired);
                    changes.Details.Add(entry);
                    break;

                case Budget budget when entry.State != EntityState.Deleted: // BR-008 minimum, BR-006 maximum
                    ValidateBudgetAmount(entry, budget);
                    changes.Budgets.Add(entry);
                    break;

                case Review review: // BR-003 review count
                    if (Writes(entry, nameof(review.Rating)) && !Enum.IsDefined(review.Rating))
                        throw new BusinessRuleValidationException(ErrorMessages.RatingOutOfRange, nameof(review.Rating));
                    changes.Reviews.Add(entry);
                    break;

                case Person person: // Actors and reviewers share the same name fields.
                    RequireText(entry, nameof(person.Name), person.Name, ErrorMessages.NameRequired);
                    RequireText(entry, nameof(person.LastName), person.LastName, ErrorMessages.LastNameRequired);
                    break;

                case Actor actor: // BR-009 actor in use
                    if (entry.State == EntityState.Deleted) changes.DeletedActors.Add(actor.Id);
                    else changes.Actors.Add(entry);
                    break;

                case Genre genre when entry.State == EntityState.Deleted: // BR-010 genre in use
                    changes.DeletedGenres.Add(genre.Id);
                    break;

                case Genre genre when Writes(entry, nameof(Genre.Name)): // BR-005 and BR-006
                    RequireText(entry, nameof(genre.Name), genre.Name, ErrorMessages.GenreNameRequired);
                    changes.GenreNames[Id(entry)] = genre.Name;
                    break;

                case Currencies currency when Writes(entry, nameof(Currencies.Name)): // BR-006
                    changes.CurrencyNames[Id(entry)] = currency.Name;
                    break;

                case BusinessRuleSettings settings:
                    changes.Settings = settings;
                    changes.ReviewLimitsChanged = Writes(entry, nameof(settings.MaxReviewsPerMovie))
                        || Writes(entry, nameof(settings.MaxReviewsPerOlderMovie))
                        || Writes(entry, nameof(settings.OlderMovieAgeThreshold));
                    changes.DocumentaryLimitsChanged = Writes(entry, nameof(settings.MaxActorsPerDocumentary))
                        || Writes(entry, nameof(settings.MaxDocumentaryBudget));
                    break;

                // EF represents the many-to-many MovieActor table with a shared dictionary.
                case Dictionary<string, object> when entry.Metadata.Name == "MovieActor": // BR-002 and BR-005
                    changes.Credits.Add(entry);
                    break;
            }
        }

        await ValidateReferencesAsync(changes, entries);
        await ValidateTitlesAsync(changes.Movies);
        await ValidateDetailsAsync(changes.Details);
        await ValidateCastMembershipAsync(changes.Credits);
        await ValidateDeletionsAsync(changes);

        var refresh = await PrepareReviewRefreshAsync(changes);
        BusinessRuleSettings? storedSettings = null;
        if (changes.AffectLimits)
        {
            var limits = changes.Settings ?? await GetSettingsAsync();
            ValidateMinimumBudgets(changes.Budgets, limits);
            await ValidateDocumentariesAsync(changes, limits);

            // A pending settings edit can be partial. Only reuse a row read from the database.
            if (changes.Settings is null) storedSettings = limits;
        }
        return new SavePlan(refresh, storedSettings);
    }

    private sealed class PendingChanges
    {
        public List<EntityEntry> Movies { get; } = [];
        public List<EntityEntry> Details { get; } = [];
        public List<EntityEntry> Budgets { get; } = [];
        public List<EntityEntry> Reviews { get; } = [];
        public List<EntityEntry> Credits { get; } = [];
        public List<EntityEntry> Actors { get; } = [];
        public List<int> DeletedActors { get; } = [];
        public List<int> DeletedGenres { get; } = [];
        public Dictionary<int, string> GenreNames { get; } = [];
        public Dictionary<int, string> CurrencyNames { get; } = [];
        public BusinessRuleSettings? Settings { get; set; }
        public bool ReviewLimitsChanged { get; set; }
        public bool DocumentaryLimitsChanged { get; set; }
        public bool AffectLimits => DocumentaryLimitsChanged || Movies.Count > 0 ||
            Details.Count > 0 || Budgets.Count > 0 || Credits.Count > 0 || GenreNames.Count > 0 || CurrencyNames.Count > 0;
    }

    private static void ValidateMinimumBudgets(List<EntityEntry> budgets, BusinessRuleSettings settings)
    {
        // BR-008 start
        foreach (var entry in budgets)
        {
            if (!Writes(entry, nameof(Budget.Amount))) continue;
            var budget = (Budget)entry.Entity;
            if (budget.Amount < settings.MinMovieBudget)
                throw new BusinessRuleValidationException(ErrorMessages.BudgetBelowMinimum(settings.MinMovieBudget),
                    nameof(MovieDTO.BudgetAmount));
        }
        // BR-008 finish
    }

    // BR-003 start
    private async Task<ReviewRefreshPlan> PrepareReviewRefreshAsync(PendingChanges changes)
    {
        var plan = new ReviewRefreshPlan { AllMovies = changes.ReviewLimitsChanged };
        foreach (var movie in changes.Movies)
            if (movie.State == EntityState.Modified && Writes(movie, nameof(MovieMetadata.Year)))
                plan.MovieIds.Add(Id(movie));

        // Read the stored source even for a detached review attached with only the changed fields.
        var existing = changes.Reviews.Where(e => e.State == EntityState.Deleted ||
            (e.State == EntityState.Modified && (Writes(e, nameof(Review.MovieId))
                || Writes(e, nameof(Review.CreatedAtUtc)) || Writes(e, nameof(Review.ArchivedAtUtc))))).ToArray();
        if (existing.Length > 0)
        {
            var ids = existing.Select(e => Id(e)).ToArray();
            var stored = await context.Review.Where(r => ids.Contains(r.Id))
                .Select(r => new { r.Id, r.MovieId, r.ArchivedAtUtc }).ToDictionaryAsync(r => r.Id);
            foreach (var entry in existing)
            {
                if (!stored.TryGetValue(Id(entry), out var previous)) continue;
                plan.MovieIds.Add(previous.MovieId);
                if (entry.State == EntityState.Deleted) continue;

                var review = (Review)entry.Entity;
                var destination = Writes(entry, nameof(Review.MovieId)) ? review.MovieId : previous.MovieId;
                if (destination <= 0)
                {
                    // This review moved to a movie that is being created in the same save.
                    plan.NewDestinations.Add(review);
                    continue;
                }
                plan.MovieIds.Add(destination);
                if (destination != previous.MovieId || (Writes(entry, nameof(Review.ArchivedAtUtc))
                    && previous.ArchivedAtUtc != null && review.ArchivedAtUtc == null))
                    plan.ProtectedMovies.Add(destination);
            }
        }

        // New graphs get their movie IDs only after SaveChanges.
        foreach (var entry in changes.Reviews.Where(e => e.State == EntityState.Added))
        {
            var review = (Review)entry.Entity;
            if (review.MovieId > 0) plan.MovieIds.Add(review.MovieId);
            else plan.NewReviews.Add(review);
        }

        // Serialize competing API writes to the same movie before inserting or deleting.
        foreach (var movieId in plan.MovieIds.Where(id => id > 0).Order())
            await context.Database.SqlQuery<int>($"""
                SELECT Id AS [Value] FROM dbo.MovieMetadata WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = {movieId}
                """).SingleAsync();
        return plan;
    }
    // BR-003 finish

    // EF stores temporary keys for new graphs in the change tracker until SQL assigns their IDs.
    private static int Id(EntityEntry entry, string property = "Id") => (int)entry.Property(property).CurrentValue!;
    private static bool Writes(EntityEntry entry, string property) =>
        entry.State == EntityState.Added || (entry.State == EntityState.Modified && entry.Property(property).IsModified);
}
