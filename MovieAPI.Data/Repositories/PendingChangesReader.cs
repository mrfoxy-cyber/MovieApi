using System.Collections.Immutable;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Core.Snapshots;

namespace MovieAPI.Data.Repositories;

/// <summary>Fetch stored facts for the requested checks without revisiting the EF change tracker.</summary>
internal sealed partial class PendingChangesReader(MovieContext context, ValidationPlan plan)
{
    public async Task<ImmutableArray<ReferenceEdit>> ReadMissingReferencesAsync()
    {
        var missing = ImmutableArray.CreateBuilder<ReferenceEdit>();
        foreach (var group in plan.References.GroupBy(k => k.Field))
        {
            var ids = group.Where(k => !k.Deleted && k.Id > 0).Select(k => k.Id).ToArray();
            HashSet<int> found = ids.Length == 0 ? [] : await Keys(group.Key).Where(id => ids.Contains(id)).ToHashSetAsync();
            foreach (var key in group)
                if (!found.Contains(key.Id)) missing.Add(key);
        }
        return missing.ToImmutable();
    }

    private IQueryable<int> Keys(string field) => field switch
    {
        "GenreId" => context.Genre.Select(g => g.Id),
        "LanguageId" => context.Set<Languages>().Select(l => l.Id),
        "BudgetId" => context.Set<Budget>().Select(b => b.Id),
        "CurrencyId" => context.Set<Currencies>().Select(c => c.Id),
        "PersonId" or "ReviewerId" => context.Set<Person>().Select(p => p.Id),
        "ActorId" => context.Actor.Select(a => a.Id),
        "MovieId" => context.MovieMetadata.Select(m => m.Id),
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown reference")
    };

    // BR-003 start
    public async Task<ImmutableArray<ReviewChangeSnapshot>> ReadReviewChangesAsync()
    {
        if (plan.Reviews.IsEmpty) return [];
        var reviews = ImmutableArray.CreateBuilder<ReviewChangeSnapshot>(plan.Reviews.Length);
        // Detached updates can omit both the source ID and the original archive timestamp.
        var inserted = plan.AddedReviews;
        var deleted = plan.DeletedReviews;
        var existing = plan.Reviews.Where(r => !inserted.Contains(r.ReviewId)).ToDictionary(r => r.ReviewId);
        if (existing.Count > 0)
        {
            var ids = existing.Keys.ToArray();
            var stored = context.Review.Where(r => ids.Contains(r.Id))
                .Select(r => new { r.Id, r.MovieId, Archived = r.ArchivedAtUtc != null });
            await foreach (var previous in stored.AsAsyncEnumerable())
            {
                var edit = existing[previous.Id];
                reviews.Add(new(previous.MovieId, deleted.Contains(edit.ReviewId) ? null : edit.MovieId ?? previous.MovieId,
                    previous.Archived, edit.Archived ?? previous.Archived));
            }
        }

        foreach (var added in plan.Reviews.Where(r => inserted.Contains(r.ReviewId)))
            reviews.Add(new(null, added.MovieId, false, added.Archived == true));

        return reviews.DrainToImmutable();
    }
    // BR-003 finish
}
