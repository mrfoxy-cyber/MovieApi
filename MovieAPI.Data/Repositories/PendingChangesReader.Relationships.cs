using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

internal sealed partial class PendingChangesReader
{
    /// <summary>Check duplicates within this save and against unchanged movies. Excluding replaced titles lets a film keep its own title during an edit.</summary>
    private async Task ReadTitlesAsync(List<EntityEntry> movies)
    {
        var titles = movies.Where(e => Writes(e, nameof(MovieMetadata.Title)))
            .Select(e => ((MovieMetadata)e.Entity).Title).ToArray();
        if (titles.Length == 0) return;

        // A movie can keep its own title, including a change in capitalization.
        var replaced = movies.Where(e => e.State == EntityState.Deleted || Writes(e, nameof(MovieMetadata.Title)))
            .Select(e => Id(e)).ToArray();
        facts.Titles = titles;
        facts.StoredTitleMatch = await context.MovieMetadata.AnyAsync(m => !replaced.Contains(m.Id) && titles.Contains(m.Title));
    }

    /// <summary>Check both ends of a details row so a movie cannot acquire two sets of details and two films cannot share a budget.</summary>
    private async Task ReadDetailsAsync(List<EntityEntry> details)
    {
        var links = details.Where(e => Writes(e, nameof(MovieDetails.MovieId)) ||
            Writes(e, nameof(MovieDetails.BudgetId))).ToArray();
        if (links.Length == 0) return;

        var replaced = links.Concat(details.Where(e => e.State == EntityState.Deleted)).Select(e => Id(e)).ToArray();
        var existing = context.Set<MovieDetails>().Where(d => !replaced.Contains(d.Id));

        var movies = links.Select(e => Id(e, nameof(MovieDetails.MovieId))).ToArray();
        facts.DetailMovieIds = movies;
        facts.StoredMovieLink = await existing.AnyAsync(d => movies.Contains(d.MovieId));

        var budgets = links.Select(e => Id(e, nameof(MovieDetails.BudgetId))).ToArray();
        facts.DetailBudgetIds = budgets;
        facts.StoredBudgetLink = await existing.AnyAsync(d => budgets.Contains(d.BudgetId));
    }

    /// <summary>Compare exact movie and actor pairs. Matching the two ID lists separately could mistake a credit on another film for a duplicate.</summary>
    private async Task ReadCastMembershipAsync(List<EntityEntry> credits)
    {
        var added = credits.Where(e => e.State == EntityState.Added)
            .Select(e => (MovieId: Id(e, "MovieId"), ActorId: Id(e, "ActorId"))).ToHashSet();
        if (added.Count == 0) return;

        var movies = added.Select(c => c.MovieId).Distinct().ToArray();
        var actors = added.Select(c => c.ActorId).Distinct().ToArray();
        var existing = await context.MovieMetadata.Where(m => movies.Contains(m.Id))
            .SelectMany(m => m.Actors.Where(a => actors.Contains(a.Id)),
                (m, a) => new { MovieId = m.Id, ActorId = a.Id }).ToListAsync();
        facts.AddedCredits.UnionWith(added);
        facts.StoredCredits.AddRange(existing.Select(c => (c.MovieId, c.ActorId)));
    }

    /// <summary>Find the pending and stored links that would survive each deletion.</summary>
    /// <remarks>A stored reference may disappear when a movie moves or is deleted in the same operation. New links in the change tracker can also prevent a deletion that looks safe in SQL alone.</remarks>
    private async Task ReadDeletionsAsync(TrackedChanges changes)
    {
        foreach (var actorId in changes.DeletedActors)
        {
            var credits = changes.Credits.Where(e => Id(e, "ActorId") == actorId).ToArray();
            var removed = credits.Where(e => e.State == EntityState.Deleted).Select(e => Id(e, "MovieId"))
                .Concat(changes.Movies.Where(e => e.State == EntityState.Deleted).Select(e => Id(e))).ToArray();
            facts.DeletedActors.Add(new(actorId, credits.Any(e => e.State == EntityState.Added),
                await context.MovieMetadata.AnyAsync(m => !removed.Contains(m.Id) && m.Actors.Any(a => a.Id == actorId))));
        }

        foreach (var genreId in changes.DeletedGenres)
        {
            var moved = changes.Movies.Where(e => e.State == EntityState.Deleted || Writes(e, nameof(MovieMetadata.GenreId)))
                .ToArray();
            var replaced = moved.Select(e => Id(e)).ToArray();
            facts.DeletedGenres.Add(new(genreId,
                moved.Any(e => e.State != EntityState.Deleted && Id(e, "GenreId") == genreId),
                await context.MovieMetadata.AnyAsync(m => m.GenreId == genreId && !replaced.Contains(m.Id))));
        }
    }
}
