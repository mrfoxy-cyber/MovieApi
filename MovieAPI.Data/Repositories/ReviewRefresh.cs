using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

// BR-003 start
internal sealed class ReviewRefreshPlan
{
    public bool AllMovies { get; init; }
    public HashSet<int> MovieIds { get; } = [];
    public List<Review> NewReviews { get; } = [];
    public List<Review> NewDestinations { get; } = [];
    public HashSet<int> ProtectedMovies { get; } = [];
    public bool RequiresRefresh => AllMovies || MovieIds.Count > 0 || NewReviews.Count > 0 || NewDestinations.Count > 0;
}

/// <summary>ReviewRefresh applies the limits to affected movies and synchronizes tracked reviews with SQL changes before commit.</summary>
/// <remarks>
/// C# calculates a limit from each movie's release year and the current UTC year. One JSON batch
/// sends those limits to SQL Server, which ranks retained reviews by creation time and then ID.
/// Only changed archive timestamps come back. This keeps the review history in the database, but
/// a catalog-wide refresh still has to rank the reviews for every affected movie.
/// </remarks>
internal sealed class ReviewRefresh(MovieContext context, TimeProvider clock)
{
    private sealed record ArchiveChange(int Id, int MovieId, DateTimeOffset? ArchivedAtUtc);

    /// <summary>Reconcile active slots and reject a transfer or manual reactivation that would displace a review at a protected destination.</summary>
    /// <remarks>
    /// The stored procedure runs inside the caller's transaction, so a conflict rolls back the edit and
    /// the visibility changes together. Updating EF's original and current timestamps prevents a later
    /// save from treating the procedure's work as another pending edit.
    /// </remarks>
    public async Task ApplyAsync(ReviewRefreshPlan plan, BusinessRuleSettings settings,
        CancellationToken cancellationToken = default)
    {
        plan.MovieIds.UnionWith(plan.NewReviews.Select(r => r.MovieId));
        foreach (var review in plan.NewDestinations)
        {
            plan.MovieIds.Add(review.MovieId);
            plan.ProtectedMovies.Add(review.MovieId);
        }
        var query = context.MovieMetadata.Where(m => m.Reviews.Any());
        if (!plan.AllMovies)
            query = query.Where(m => plan.MovieIds.Contains(m.Id));

        var movies = await query.Select(m => new { m.Id, m.Year }).ToListAsync(cancellationToken);
        if (movies.Count == 0) return;

        var year = clock.GetUtcNow().Year;
        var limits = JsonSerializer.Serialize(movies.Select(m => new
        {
            MovieId = m.Id,
            ActiveLimit = settings.GetReviewLimit(m.Year, year)
        }));
        var changes = await context.Database.SqlQuery<ArchiveChange>(
            $"EXEC dbo.RefreshActiveReviews @Limits = {limits}").ToListAsync(cancellationToken);

        // A transfer or manual reactivation must not displace an active review.
        // Throw before commit so the original edit and the archive changes roll back together.
        if (changes.Any(c => c.ArchivedAtUtc != null && plan.ProtectedMovies.Contains(c.MovieId)))
            throw new BusinessRuleConflictException("The movie has reached its review limit.");

        // SQL writes bypass EF. Keep tracked reviews in sync for later work in this scope.
        if (changes.Count == 0) return;
        var byId = changes.ToDictionary(c => c.Id);
        foreach (var entry in context.ChangeTracker.Entries<Review>().ToArray())
        {
            if (!byId.TryGetValue(entry.Entity.Id, out var change)) continue;
            var archive = entry.Property(r => r.ArchivedAtUtc);
            archive.CurrentValue = archive.OriginalValue = change.ArchivedAtUtc;
            archive.IsModified = false;
        }
    }
}
// BR-003 finish
