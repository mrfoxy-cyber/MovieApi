using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

/// <summary>Checks the combined effect of one save while the transaction holds the reads stable.</summary>
internal sealed partial class BusinessRuleValidator(MovieContext context)
{
    public Task<BusinessRuleSettings> GetSettingsAsync() =>
        context.Set<BusinessRuleSettings>().AsNoTracking().SingleAsync(s => s.Id == 1);

    public async Task ValidateAsync(EntityEntry[] entries)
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

        await LockReviewedMoviesAsync(changes.Reviews);
        if (!changes.AffectLimits) return;
        var limits = changes.Settings ?? await GetSettingsAsync();
        ValidateMinimumBudgets(changes.Budgets, limits);
        await ValidateDocumentariesAsync(changes, limits);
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
        public bool AffectLimits => Settings is not null || Movies.Count > 0 ||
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
    // Serialize API submissions before inserting. The trigger ranks the committed and incoming
    // reviews together, including when a single SQL statement inserts several reviews.
    private async Task LockReviewedMoviesAsync(List<EntityEntry> reviews)
    {
        var movieIds = reviews.Where(e => Writes(e, nameof(Review.MovieId)))
            .Select(e => Id(e, nameof(Review.MovieId))).Where(id => id > 0).Distinct().Order();
        foreach (var movieId in movieIds)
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
