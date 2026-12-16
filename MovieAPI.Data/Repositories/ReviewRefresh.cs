using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

// BR-003 start
/// <summary>ReviewRefresh applies the limits to affected movies and synchronizes tracked reviews with SQL changes before commit.</summary>
/// <remarks>
/// C# calculates a limit from each movie's release year and the current UTC year. One JSON batch
/// sends those limits to SQL Server, which ranks retained reviews by creation time and then ID.
/// Only changed archive timestamps come back. This keeps the review history in the database, but
/// a catalog-wide refresh still has to rank the reviews for every affected movie.
/// </remarks>
internal sealed class ReviewRefresh(MovieContext context, IBusinessRuleValidator rules, TimeProvider clock)
{
    private sealed record ArchiveChange(int Id, int MovieId, DateTimeOffset? ArchivedAtUtc);

    public async Task LockMoviesAsync(ReviewRefreshPlan plan)
    {
        // Acquire locks in stable order before inserting or deleting reviews.
        foreach (var movieId in plan.MovieIds.Where(id => id > 0).Order())
            await context.Database.SqlQuery<int>($"""
                SELECT Id AS [Value] FROM dbo.MovieMetadata WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = {movieId}
                """).SingleAsync();
    }

    /// <summary>Reconcile active slots and reject a transfer or manual reactivation that would displace a review at a protected destination.</summary>
    /// <remarks>
    /// The stored procedure runs inside the caller's transaction, so a conflict rolls back the edit and
    /// the visibility changes together. Updating EF's original and current timestamps prevents a later
    /// save from treating the procedure's work as another pending edit.
    /// </remarks>
    public async Task ApplyAsync(ReviewRefreshPlan plan, BusinessRuleSettings settings,
        CancellationToken cancellationToken = default)
    {
        var limits = await BuildLimitsAsync(plan, settings, cancellationToken);
        if (limits is null) return;

        // A catalog refresh can change many more reviews than this context has loaded.
        // Keep only tracked timestamps and possible conflicts until validation succeeds.
        var tracked = context.Review.Local;
        var updates = new List<(EntityEntry<Review> Entry, DateTimeOffset? ArchivedAtUtc)>();
        var archived = new HashSet<int>();
        var changes = context.Database.SqlQuery<ArchiveChange>(
            $"EXEC dbo.RefreshActiveReviews @Limits = {limits}").AsAsyncEnumerable();
        await foreach (var change in changes.WithCancellation(cancellationToken))
        {
            if (change.ArchivedAtUtc != null && plan.ProtectedMovies.Contains(change.MovieId))
                archived.Add(change.MovieId);
            if (tracked.FindEntry(change.Id) is { } entry)
                updates.Add((entry, change.ArchivedAtUtc));
        }
        rules.ValidateRefresh(plan, archived).ThrowIfInvalid();

        foreach (var (entry, timestamp) in updates)
        {
            var archive = entry.Property(r => r.ArchivedAtUtc);
            archive.CurrentValue = archive.OriginalValue = timestamp;
            archive.IsModified = false;
        }
    }

    private async Task<string?> BuildLimitsAsync(ReviewRefreshPlan plan, BusinessRuleSettings settings,
        CancellationToken cancellationToken)
    {
        var query = context.MovieMetadata.Where(m => m.Reviews.Any());
        if (!plan.AllMovies)
            query = query.Where(m => plan.MovieIds.Contains(m.Id));

        var year = clock.GetUtcNow().Year;
        var movies = query.Select(m => new { m.Id, m.Year }).AsAsyncEnumerable();
        using var buffer = new MemoryStream();
        using var json = new Utf8JsonWriter(buffer);
        json.WriteStartArray();
        var any = false;
        await foreach (var m in movies.WithCancellation(cancellationToken))
        {
            any = true;
            JsonSerializer.Serialize(json, new { MovieId = m.Id, ActiveLimit = rules.GetReviewLimit(settings, m.Year, year) });
        }
        if (!any) return null;
        json.WriteEndArray();
        json.Flush();
        return System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
// BR-003 finish
