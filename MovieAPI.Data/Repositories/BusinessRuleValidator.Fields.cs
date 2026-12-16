using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.Validation;

namespace MovieAPI.Data.Repositories;

internal sealed partial class BusinessRuleValidator
{
    /// <summary>Use the EF model's length limits for written properties so callers that bypass DTO validation still get field errors.</summary>
    private static void ValidateTextLengths(EntityEntry entry)
    {
        if (entry.State == EntityState.Deleted) return;
        foreach (var property in entry.Properties)
        {
            if (entry.State != EntityState.Added && !property.IsModified) continue;
            if (property.Metadata.GetMaxLength() is not int limit ||
                property.CurrentValue is not string value || value.Length <= limit) continue;

            var field = property.Metadata.Name;
            var message = field == nameof(MovieMetadata.Title)
                ? string.Format(ErrorMessages.MovieTitleTooLong, field, limit)
                : ErrorMessages.TextTooLong(field, limit);
            throw new BusinessRuleValidationException(message, field);
        }
    }

    /// <summary>Check only fields being written. An attached partial update can leave every other property at its default value.</summary>
    private static void ValidateMovieFields(EntityEntry entry, MovieMetadata movie)
    {
        if (Writes(entry, nameof(movie.Title))) MovieFieldRules.ValidateTitle(movie.Title);
        if (Writes(entry, nameof(movie.Year))) MovieFieldRules.ValidateYear(movie.Year, entry.State == EntityState.Added);
        if (Writes(entry, nameof(movie.Duration))) MovieFieldRules.ValidateDuration(movie.Duration);
    }

    private static void RequireText(EntityEntry entry, string field, string? value, string message)
    {
        if (Writes(entry, field) && string.IsNullOrWhiteSpace(value))
            throw new BusinessRuleValidationException(message, field);
    }

    private static void ValidateBudgetAmount(EntityEntry entry, Budget budget)
    {
        if (Writes(entry, nameof(budget.Amount)) && MovieFieldRules.BudgetAmountError(budget.Amount) is { } error)
            throw new BusinessRuleValidationException(error, nameof(IMovieDetailFields.BudgetAmount));
    }

    /// <summary>Check changed foreign keys against both the pending save and the database.</summary>
    /// <remarks>New related rows share temporary EF keys. Resolving those first allows a whole graph to be created together. Remaining distinct keys are checked in batches by target type.</remarks>
    private async Task ValidateReferencesAsync(PendingChanges changes, EntityEntry[] entries)
    {
        // BR-011 start
        await RequireAsync<Genre>(changes.Movies, nameof(MovieMetadata.GenreId), ErrorMessages.GenreNotFound);
        // BR-011 finish
        await RequireAsync<Languages>(changes.Details, nameof(MovieDetails.LanguageId), ErrorMessages.LanguageNotFound);
        await RequireAsync<Budget>(changes.Details, nameof(MovieDetails.BudgetId), ErrorMessages.BudgetNotFound);
        await RequireAsync<Currencies>(changes.Budgets, nameof(Budget.CurrencyId), ErrorMessages.CurrencyNotFound);
        await RequireAsync<Person>(changes.Reviews, nameof(Review.ReviewerId), ErrorMessages.ReviewerNotFound);
        await RequireAsync<Person>(changes.Actors, "PersonId", ErrorMessages.PersonNotFound);
        await RequireAsync<Actor>(changes.Credits, "ActorId", ErrorMessages.ActorNotFound);
        await RequireAsync<MovieMetadata>(changes.Details.Concat(changes.Reviews).Concat(changes.Credits),
            nameof(Review.MovieId), ErrorMessages.MovieNotFound);

        async Task RequireAsync<T>(IEnumerable<EntityEntry> dependents, string field, string message) where T : class
        {
            var ids = dependents.Where(e => Writes(e, field)).Select(e => Id(e, field)).ToHashSet();
            if (ids.Count == 0) return;

            // Related rows created together share EF temporary keys until SaveChanges assigns real IDs.
            foreach (var entry in entries)
            {
                if (entry.Entity is not T) continue;
                if (entry.State == EntityState.Added) ids.Remove(Id(entry));
                if (entry.State == EntityState.Deleted && ids.Contains(Id(entry)))
                    throw new BusinessRuleValidationException(message, field);
            }
            if (ids.Count == 0) return;

            if (ids.Any(id => id <= 0) ||
                await context.Set<T>().CountAsync(row => ids.Contains(EF.Property<int>(row, "Id"))) != ids.Count)
                throw new BusinessRuleValidationException(message, field);
        }
    }
}
