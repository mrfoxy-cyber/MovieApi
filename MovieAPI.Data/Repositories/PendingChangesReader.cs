using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

/// <summary>Collect stored rows and pending changes for one save without exposing the EF change tracker to Services.</summary>
/// <remarks>Each save attempt has a fresh reader. Failed transactions and deadlock retries cannot carry facts into another attempt.</remarks>
internal sealed partial class PendingChangesReader(
    MovieContext context, IValidationService validation, IBusinessRuleValidator rules)
{
    private readonly PendingChanges facts = new();
    private readonly Dictionary<int, Review> temporaryDestinations = [];

    public async Task<PendingChanges> ReadAsync(Func<Task<BusinessRuleSettings>> readSettingsAsync)
    {
        var entries = context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToArray();
        var changes = new TrackedChanges();

        // Collect the entire save first. A genre, a budget and a cast can all change together.
        foreach (var entry in entries)
        {
            ReadFields(entry);
            switch (entry.Entity)
            {
                case MovieMetadata: // BR-001 titles, BR-005 cast, BR-006 budget
                    changes.Movies.Add(entry);
                    break;

                case MovieDetails: // BR-004 one details row, BR-007 budget ownership
                    changes.Details.Add(entry);
                    break;

                case Budget when entry.State != EntityState.Deleted: // BR-008 minimum, BR-006 maximum
                    changes.Budgets.Add(entry);
                    break;

                case Review: // BR-003 review count
                    changes.Reviews.Add(entry);
                    break;

                case Actor actor: // BR-009 actor in use
                    if (entry.State == EntityState.Deleted) changes.DeletedActors.Add(actor.Id);
                    else changes.Actors.Add(entry);
                    break;

                case Genre genre when entry.State == EntityState.Deleted: // BR-010 genre in use
                    changes.DeletedGenres.Add(genre.Id);
                    break;

                case Genre genre when Writes(entry, nameof(Genre.Name)): // BR-005 and BR-006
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

        await ReadReferencesAsync(changes, entries);
        await ReadTitlesAsync(changes.Movies);
        await ReadDetailsAsync(changes.Details);
        await ReadCastMembershipAsync(changes.Credits);
        await ReadDeletionsAsync(changes);
        await ReadReviewChangesAsync(changes);
        SettingsChanged = changes.Settings is not null;
        if (changes.AffectLimits)
        {
            facts.Settings = changes.Settings ?? await readSettingsAsync();
            await ReadMovieLimitsAsync(changes);
        }
        return facts;
    }

    public bool SettingsChanged { get; private set; }

    private sealed class TrackedChanges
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

    // BR-003 start
    private async Task ReadReviewChangesAsync(TrackedChanges changes)
    {
        facts.ReviewLimitsChanged = changes.ReviewLimitsChanged;
        foreach (var movie in changes.Movies)
            if (movie.State == EntityState.Modified && Writes(movie, nameof(MovieMetadata.Year)))
                facts.MoviesWithChangedYear.Add(Id(movie));

        // Detached updates can omit both the source ID and the original archive timestamp.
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
                int? destination = entry.State == EntityState.Deleted ? null :
                    Writes(entry, nameof(Review.MovieId)) ? Destination(entry) : previous.MovieId;
                var archived = Writes(entry, nameof(Review.ArchivedAtUtc))
                    ? ((Review)entry.Entity).ArchivedAtUtc : previous.ArchivedAtUtc;
                facts.Reviews.Add(new(previous.MovieId, destination, previous.ArchivedAtUtc != null, archived != null));
            }
        }

        foreach (var entry in changes.Reviews.Where(e => e.State == EntityState.Added))
            facts.Reviews.Add(new(null, Destination(entry), false, ((Review)entry.Entity).ArchivedAtUtc != null));
    }

    private int Destination(EntityEntry entry)
    {
        var id = Id(entry, nameof(Review.MovieId));
        if (entry.Property(nameof(Review.MovieId)).IsTemporary || id <= 0)
            temporaryDestinations[id] = (Review)entry.Entity;
        return id;
    }

    // Only the persistence layer needs to know when EF replaces a temporary key.
    public void ResolveGeneratedKeys(ReviewRefreshPlan plan)
    {
        foreach (var (key, review) in temporaryDestinations)
        {
            if (plan.MovieIds.Remove(key)) plan.MovieIds.Add(review.MovieId);
            if (plan.ProtectedMovies.Remove(key)) plan.ProtectedMovies.Add(review.MovieId);
        }
    }

    public async Task LockMoviesAsync(ReviewRefreshPlan plan)
    {
        // Acquire locks in stable order before inserting or deleting reviews.
        foreach (var movieId in plan.MovieIds.Where(id => id > 0).Order())
            await context.Database.SqlQuery<int>($"""
                SELECT Id AS [Value] FROM dbo.MovieMetadata WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = {movieId}
                """).SingleAsync();
    }
    // BR-003 finish

    // EF stores temporary keys for new graphs in the change tracker until SQL assigns their IDs.
    private static int Id(EntityEntry entry, string property = "Id") => (int)entry.Property(property).CurrentValue!;
    private static bool Writes(EntityEntry entry, string property) =>
        entry.State == EntityState.Added || (entry.State == EntityState.Modified && entry.Property(property).IsModified);
}
