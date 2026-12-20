using System.Collections.Immutable;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.ChangeTracking;

/// <summary>Collect scalar edits for one save. Only generated key handles survive capture in Data.</summary>
internal sealed class ChangeFrontierBuilder
{
    private static ImmutableArray<T>.Builder Buffer<T>() => ImmutableArray.CreateBuilder<T>(0);

    private readonly List<(Type, int)> added = [];
    private readonly List<(Type, int)> deleted = [];
    private readonly HashSet<(Type Target, string Field, int Id)> references = [];
    private readonly ImmutableArray<TextLength>.Builder lengths = Buffer<TextLength>();
    private readonly ImmutableArray<RequiredText>.Builder requiredTexts = Buffer<RequiredText>();
    private readonly ImmutableArray<FieldWrite>.Builder writtenFields = Buffer<FieldWrite>();
    private readonly ImmutableArray<int>.Builder durations = Buffer<int>();
    private readonly ImmutableArray<int>.Builder defaultMinimumAges = Buffer<int>();
    private readonly ImmutableArray<int>.Builder overrideMinimumAges = Buffer<int>();
    private readonly ImmutableArray<string?>.Builder viewingCountries = Buffer<string?>();
    private readonly ImmutableArray<Rating>.Builder ratings = Buffer<Rating>();
    private readonly ImmutableArray<TitleEdit>.Builder titles = Buffer<TitleEdit>();
    private readonly ImmutableArray<GenreEdit>.Builder genres = Buffer<GenreEdit>();
    private readonly ImmutableArray<YearEdit>.Builder years = Buffer<YearEdit>();
    private readonly ImmutableArray<DetailLink>.Builder details = Buffer<DetailLink>();
    private readonly ImmutableArray<BudgetEdit>.Builder budgets = Buffer<BudgetEdit>();
    private readonly ImmutableArray<Credit>.Builder addedCredits = Buffer<Credit>();
    private readonly ImmutableArray<Credit>.Builder removedCredits = Buffer<Credit>();
    private readonly ImmutableArray<ReviewEdit>.Builder reviews = Buffer<ReviewEdit>();
    private readonly ImmutableArray<GenreRename>.Builder renamedGenres = Buffer<GenreRename>();
    private readonly ImmutableArray<int>.Builder renamedCurrencies = Buffer<int>();
    private SettingEdits? settings;

    public bool SettingsChanged => settings.HasValue;
    public Dictionary<(Type, int), PropertyEntry> GeneratedKeys { get; } = [];

    public void Capture(EntityEntry entry)
    {
        // A cast link has a composite key and no independent entity ID.
        if (entry.Metadata.Name == "MovieActor")
        {
            var credit = new Credit((int)entry.CurrentValues["MovieId"]!, (int)entry.CurrentValues["ActorId"]!);
            if (entry.State == EntityState.Added)
            {
                addedCredits.Add(credit);
                CaptureFields(entry, null);
            }
            if (entry.State == EntityState.Deleted) removedCredits.Add(credit);
            return;
        }

        var id = CaptureIdentity(entry);
        if (entry.State != EntityState.Deleted)
            CaptureFields(entry, id);
        CaptureBusinessChanges(entry, id);
    }

    private int CaptureIdentity(EntityEntry entry)
    {
        var key = entry.Property(entry.Metadata.FindPrimaryKey()!.Properties.Single());
        var id = (int)key.CurrentValue!;
        var identity = (entry.Metadata.ClrType, id);
        if (entry.State == EntityState.Deleted) deleted.Add(identity);
        if (entry.State == EntityState.Added)
        {
            added.Add(identity);
            if (key.IsTemporary && entry.Entity is MovieMetadata or MovieDetails or Budget or Genre or Currencies)
                GeneratedKeys.Add(identity, key);
        }
        return id;
    }

    private void CaptureFields(EntityEntry entry, int? id)
    {
        var inserting = entry.State == EntityState.Added;
        foreach (var property in entry.Properties)
        {
            if (!inserting && !property.IsModified) continue;
            var field = property.Metadata;
            var behavior = inserting ? field.GetBeforeSaveBehavior() : field.GetAfterSaveBehavior();
            if (behavior != PropertySaveBehavior.Save) continue;

            // Keys are represented by Added, Deleted and the two credit collections.
            // Record the write even when a nullable field is cleared or no rule uses its value.
            // Required strings can still be null before validation. Avoid boxing non-nullable scalars.
            var canBeNull = !field.ClrType.IsValueType || field.IsNullable;
            var isNull = canBeNull && property.CurrentValue is null;
            if (id is int rowId && !field.IsPrimaryKey())
                writtenFields.Add(new(entry.Metadata.ClrType, rowId, field.Name, isNull));
            if (isNull) continue;

            if (field.GetMaxLength() is int limit && property.CurrentValue is string text)
                lengths.Add(new(field.Name, text.Length, limit));

            // Tracked values include shadow properties and temporary foreign keys for new graphs.
            foreach (var fk in field.GetContainingForeignKeys())
                references.Add((fk.PrincipalEntityType.ClrType, field.Name, (int)property.CurrentValue!));
        }
    }

    private void CaptureBusinessChanges(EntityEntry entry, int id)
    {
        bool Writes(string name) => entry.State == EntityState.Added ||
            (entry.State == EntityState.Modified && entry.Property(name).IsModified);

        T? Written<T>(string name) where T : struct => Writes(name) ? (T)entry.CurrentValues[name]! : null;

        switch (entry.Entity)
        {
            case MovieMetadata movie:
                if (Writes(nameof(movie.Title))) titles.Add(new(id, movie.Title));
                if (Writes(nameof(movie.Year))) years.Add(new(id, movie.Year));
                if (Writes(nameof(movie.Duration))) durations.Add(movie.Duration);
                if (Writes(nameof(movie.DefaultMinimumAge))) defaultMinimumAges.Add(movie.DefaultMinimumAge);
                if (Written<int>(nameof(movie.GenreId)) is int genreId) genres.Add(new(id, genreId));
                break;

            // BR-012 start
            case MovieAgeOverride rating:
                // A detached edit can change one of these columns without loading the other.
                if (Writes(nameof(rating.CountryCode))) viewingCountries.Add(rating.CountryCode);
                if (Writes(nameof(rating.MinimumAge))) overrideMinimumAges.Add(rating.MinimumAge);
                break;
            // BR-012 finish

            case MovieDetails row:
                if (Writes(nameof(row.Synopsis))) requiredTexts.Add(new(TextField.Synopsis, row.Synopsis));
                var link = new DetailLink(id, Written<int>(nameof(row.MovieId)), Written<int>(nameof(row.BudgetId)));
                if (link.MovieId.HasValue || link.BudgetId.HasValue) details.Add(link);
                break;

            case Budget budget:
                var edit = new BudgetEdit(id, Written<decimal>(nameof(budget.Amount)), Written<int>(nameof(budget.CurrencyId)));
                if (edit.Amount.HasValue || edit.CurrencyId.HasValue) budgets.Add(edit);
                break;

            case Review review:
                if (Writes(nameof(review.Rating))) ratings.Add(review.Rating);
                reviews.Add(new(id, Written<int>(nameof(review.MovieId)),
                    Writes(nameof(review.ArchivedAtUtc)) ? review.ArchivedAtUtc.HasValue : null,
                    Writes(nameof(review.CreatedAtUtc))));
                break;

            case Person person:
                if (Writes(nameof(person.Name))) requiredTexts.Add(new(TextField.Name, person.Name));
                if (Writes(nameof(person.LastName))) requiredTexts.Add(new(TextField.LastName, person.LastName));
                break;

            case Genre genre when Writes(nameof(genre.Name)):
                requiredTexts.Add(new(TextField.GenreName, genre.Name));
                if (entry.State == EntityState.Modified) renamedGenres.Add(new(id, genre.Name));
                break;

            case Currencies currency when entry.State == EntityState.Modified && Writes(nameof(currency.Name)):
                renamedCurrencies.Add(id);
                break;

            case BusinessRuleSettings rules:
                if (settings.HasValue) throw new InvalidOperationException("Only one settings row can change per save.");
                settings = new(
                    Written<int>(nameof(rules.MaxActorsPerDocumentary)),
                    Written<decimal>(nameof(rules.MaxDocumentaryBudget)),
                    Written<decimal>(nameof(rules.MinMovieBudget)),
                    Written<int>(nameof(rules.MaxReviewsPerMovie)),
                    Written<int>(nameof(rules.MaxReviewsPerOlderMovie)),
                    Written<int>(nameof(rules.OlderMovieAgeThreshold)));
                break;
        }
    }

    public ChangeFrontier Build()
    {
        // A dependent may have been tracked before its principal.
        var inserts = added.Count == 0 ? EntityIds.Empty : new EntityIds(added);
        var removals = deleted.Count == 0 ? EntityIds.Empty : new EntityIds(deleted);
        return new ChangeFrontier
        {
            Added = inserts,
            Deleted = removals,
            References = [.. references.Where(r => !inserts.Contains(r.Target, r.Id))
                .Select(r => new ReferenceEdit(r.Field, r.Id, removals.Contains(r.Target, r.Id)))],
            TextLengths = lengths.DrainToImmutable(),
            RequiredTexts = requiredTexts.DrainToImmutable(),
            WrittenFields = writtenFields.DrainToImmutable(),
            Durations = durations.DrainToImmutable(),
            DefaultMinimumAges = defaultMinimumAges.DrainToImmutable(),
            OverrideMinimumAges = overrideMinimumAges.DrainToImmutable(),
            ViewingCountries = viewingCountries.DrainToImmutable(),
            Ratings = ratings.DrainToImmutable(),
            Titles = titles.DrainToImmutable(),
            Genres = genres.DrainToImmutable(),
            ReleaseYears = years.DrainToImmutable(),
            Details = details.DrainToImmutable(),
            Budgets = budgets.DrainToImmutable(),
            AddedCredits = addedCredits.DrainToImmutable(),
            RemovedCredits = removedCredits.DrainToImmutable(),
            Reviews = reviews.DrainToImmutable(),
            RenamedGenres = renamedGenres.DrainToImmutable(),
            RenamedCurrencies = renamedCurrencies.DrainToImmutable(),
            Settings = settings.GetValueOrDefault()
        };
    }
}
