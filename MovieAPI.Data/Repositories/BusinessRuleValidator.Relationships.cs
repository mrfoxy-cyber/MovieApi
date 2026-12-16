using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

internal sealed partial class BusinessRuleValidator
{
    /// <summary>Check duplicates within this save and against unchanged movies. Excluding replaced titles lets a film keep its own title during an edit.</summary>
    private async Task ValidateTitlesAsync(List<EntityEntry> movies)
    {
        // BR-001 start
        var titles = movies.Where(e => Writes(e, nameof(MovieMetadata.Title)))
            .Select(e => ((MovieMetadata)e.Entity).Title).ToArray();
        if (titles.Length == 0) return;

        // A movie can keep its own title, including a change in capitalization.
        var replaced = movies.Where(e => e.State == EntityState.Deleted || Writes(e, nameof(MovieMetadata.Title)))
            .Select(e => Id(e)).ToArray();
        if (titles.Distinct(StringComparer.OrdinalIgnoreCase).Count() != titles.Length ||
            await context.MovieMetadata.AnyAsync(m => !replaced.Contains(m.Id) && titles.Contains(m.Title)))
            throw new BusinessRuleConflictException(ErrorMessages.MovieTitleInUse, field: nameof(MovieMetadata.Title));
        // BR-001 finish
    }

    /// <summary>Check both ends of a details row so a movie cannot acquire two sets of details and two films cannot share a budget.</summary>
    private async Task ValidateDetailsAsync(List<EntityEntry> details)
    {
        var links = details.Where(e => Writes(e, nameof(MovieDetails.MovieId)) ||
            Writes(e, nameof(MovieDetails.BudgetId))).ToArray();
        if (links.Length == 0) return;

        var replaced = links.Concat(details.Where(e => e.State == EntityState.Deleted)).Select(e => Id(e)).ToArray();
        var existing = context.Set<MovieDetails>().Where(d => !replaced.Contains(d.Id));

        // BR-004 start
        var movies = links.Select(e => Id(e, nameof(MovieDetails.MovieId))).ToArray();
        if (movies.Distinct().Count() != movies.Length || await existing.AnyAsync(d => movies.Contains(d.MovieId)))
            throw new BusinessRuleConflictException(ErrorMessages.MovieAlreadyHasDetails);
        // BR-004 finish

        // BR-007 start
        var budgets = links.Select(e => Id(e, nameof(MovieDetails.BudgetId))).ToArray();
        if (budgets.Distinct().Count() != budgets.Length || await existing.AnyAsync(d => budgets.Contains(d.BudgetId)))
            throw new BusinessRuleConflictException(ErrorMessages.BudgetAlreadyAssigned);
        // BR-007 finish
    }

    /// <summary>Compare exact movie and actor pairs. Matching the two ID lists separately could mistake a credit on another film for a duplicate.</summary>
    private async Task ValidateCastMembershipAsync(List<EntityEntry> credits)
    {
        // BR-002 start
        var added = credits.Where(e => e.State == EntityState.Added)
            .Select(e => (MovieId: Id(e, "MovieId"), ActorId: Id(e, "ActorId"))).ToHashSet();
        if (added.Count == 0) return;

        var movies = added.Select(c => c.MovieId).Distinct().ToArray();
        var actors = added.Select(c => c.ActorId).Distinct().ToArray();
        var existing = await context.MovieMetadata.Where(m => movies.Contains(m.Id))
            .SelectMany(m => m.Actors.Where(a => actors.Contains(a.Id)),
                (m, a) => new { MovieId = m.Id, ActorId = a.Id }).ToListAsync();
        if (existing.Any(c => added.Contains((c.MovieId, c.ActorId))))
            throw new BusinessRuleConflictException(ErrorMessages.ActorAlreadyAssigned);
        // BR-002 finish
    }

    /// <summary>Reject deletion of actors or genres that would still be referenced after this save.</summary>
    /// <remarks>A stored reference may disappear when a movie moves or is deleted in the same operation. New links in the change tracker can also prevent a deletion that looks safe in SQL alone.</remarks>
    private async Task ValidateDeletionsAsync(PendingChanges changes)
    {
        // BR-009 start
        foreach (var actorId in changes.DeletedActors)
        {
            var credits = changes.Credits.Where(e => Id(e, "ActorId") == actorId).ToArray();
            var removed = credits.Where(e => e.State == EntityState.Deleted).Select(e => Id(e, "MovieId"))
                .Concat(changes.Movies.Where(e => e.State == EntityState.Deleted).Select(e => Id(e))).ToArray();
            if (credits.Any(e => e.State == EntityState.Added) ||
                await context.MovieMetadata.AnyAsync(m => !removed.Contains(m.Id) && m.Actors.Any(a => a.Id == actorId)))
                throw new ActorHasMoviesException(actorId);
        }
        // BR-009 finish

        // BR-010 start
        foreach (var genreId in changes.DeletedGenres)
        {
            var moved = changes.Movies.Where(e => e.State == EntityState.Deleted || Writes(e, nameof(MovieMetadata.GenreId)))
                .ToArray();
            var replaced = moved.Select(e => Id(e)).ToArray();
            if (moved.Any(e => e.State != EntityState.Deleted && Id(e, "GenreId") == genreId) ||
                await context.MovieMetadata.AnyAsync(m => m.GenreId == genreId && !replaced.Contains(m.Id)))
                throw new BusinessRuleConflictException(ErrorMessages.GenreInUse);
        }
        // BR-010 finish
    }
}
