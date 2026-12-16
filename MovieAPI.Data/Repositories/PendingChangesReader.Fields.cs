using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

internal sealed partial class PendingChangesReader
{
    // Validate written fields before any lookups. A detached partial update omits other properties.
    private void ReadFields(EntityEntry entry)
    {
        void Validate(FieldWrite field) => validation.ValidateField(field).ThrowIfInvalid();

        if (entry.State == EntityState.Deleted) return;
        foreach (var property in entry.Properties)
        {
            if (entry.State != EntityState.Added && !property.IsModified) continue;
            if (property.Metadata.GetMaxLength() is int limit && property.CurrentValue is string value)
                Validate(new TextLength(property.Metadata.Name, value.Length, limit));
        }

        switch (entry.Entity)
        {
            case MovieMetadata movie:
                if (Writes(entry, nameof(movie.Title))) Validate(new MovieTitle(movie.Title));
                if (Writes(entry, nameof(movie.Year))) Validate(new ReleaseYear(movie.Year, entry.State == EntityState.Added));
                if (Writes(entry, nameof(movie.Duration))) Validate(new Duration(movie.Duration));
                break;
            case MovieDetails details when Writes(entry, nameof(details.Synopsis)):
                Validate(new RequiredText(TextField.Synopsis, details.Synopsis));
                break;
            case Budget budget when Writes(entry, nameof(budget.Amount)):
                Validate(new BudgetAmount(budget.Amount));
                facts.WrittenAmounts.Add(budget.Amount);
                break;
            case Review review when Writes(entry, nameof(review.Rating)):
                Validate(new ReviewRating(review.Rating));
                break;
            case Person person:
                if (Writes(entry, nameof(person.Name))) Validate(new RequiredText(TextField.Name, person.Name));
                if (Writes(entry, nameof(person.LastName))) Validate(new RequiredText(TextField.LastName, person.LastName));
                break;
            case Genre genre when Writes(entry, nameof(genre.Name)):
                Validate(new RequiredText(TextField.GenreName, genre.Name));
                break;
        }
    }

    /// <summary>Resolve temporary keys in the current graph first, then count surviving stored references by target type.</summary>
    private async Task ReadReferencesAsync(TrackedChanges changes, EntityEntry[] entries)
    {
        await CountAsync<Genre>(changes.Movies, nameof(MovieMetadata.GenreId));
        await CountAsync<Languages>(changes.Details, nameof(MovieDetails.LanguageId));
        await CountAsync<Budget>(changes.Details, nameof(MovieDetails.BudgetId));
        await CountAsync<Currencies>(changes.Budgets, nameof(Budget.CurrencyId));
        await CountAsync<Person>(changes.Reviews, nameof(Review.ReviewerId));
        await CountAsync<Person>(changes.Actors, "PersonId");
        await CountAsync<Actor>(changes.Credits, "ActorId");
        await CountAsync<MovieMetadata>(changes.Details.Concat(changes.Reviews).Concat(changes.Credits),
            nameof(Review.MovieId));

        async Task CountAsync<T>(IEnumerable<EntityEntry> dependents, string field) where T : class
        {
            var ids = dependents.Where(e => Writes(e, field)).Select(e => Id(e, field)).ToHashSet();
            if (ids.Count == 0) return;
            foreach (var entry in entries)
                if (entry.Entity is T && entry.State == EntityState.Added) ids.Remove(Id(entry));
            if (ids.Count == 0) return;

            var requested = ids.Count;
            foreach (var entry in entries)
                if (entry.Entity is T && entry.State == EntityState.Deleted) ids.Remove(Id(entry));
            ids.RemoveWhere(id => id <= 0);
            var count = ids.Count == 0 ? 0 :
                await context.Set<T>().CountAsync(row => ids.Contains(EF.Property<int>(row, "Id")));
            facts.References.Add(new(field, requested, count));
        }
    }
}
