using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

internal sealed partial class PendingChangesReader
{
    private sealed record MovieState(int GenreId, int? BudgetId, int CastSize);
    private sealed record BudgetState(decimal Amount, int CurrencyId);

    /// <summary>Combine stored cast sizes and budgets with pending changes before applying the documentary limits.</summary>
    /// <remarks>
    /// Renaming a genre can make every movie using it a documentary. The query includes affected films
    /// even if the caller never loaded them. A change to the limits can require a catalog-wide check.
    /// </remarks>
    private async Task ReadMovieLimitsAsync(TrackedChanges changes)
    {
        var settingsChanged = changes.DocumentaryLimitsChanged;
        var metadata = changes.Movies;
        var details = changes.Details;
        var credits = changes.Credits;
        var budgets = changes.Budgets;
        var movieIds = metadata.Select(e => Id(e)).Concat(details.Concat(credits).Select(e => Id(e, "MovieId")))
            .Distinct().ToArray();
        var genreIds = changes.GenreNames.Keys.ToArray();
        var currencyIds = changes.CurrencyNames.Keys.ToArray();
        var budgetIds = budgets.Select(e => Id(e)).ToArray();
        if (!settingsChanged && movieIds.Length + genreIds.Length + currencyIds.Length + budgetIds.Length == 0)
            return;

        // A rename or a budget edit can affect movies that were never loaded by the caller.
        var affected = context.MovieMetadata.Where(m => settingsChanged || movieIds.Contains(m.Id)
            || genreIds.Contains(m.GenreId) || (m.Details != null &&
                (budgetIds.Contains(m.Details.BudgetId) || currencyIds.Contains(m.Details.Budget.CurrencyId))));
        var movies = await affected.Select(m => new
        {
            m.Id,
            m.GenreId,
            BudgetId = m.Details == null ? (int?)null : m.Details.BudgetId,
            CastSize = m.Actors.Count
        }).ToDictionaryAsync(m => m.Id, m => new MovieState(m.GenreId, m.BudgetId, m.CastSize));

        ApplyMovieChanges(movies, metadata, details);
        if (movies.Count == 0) return;

        var finalGenreIds = movies.Values.Select(m => m.GenreId).Distinct().ToArray();
        var names = await context.Genre.AsNoTracking().Where(g => finalGenreIds.Contains(g.Id))
            .ToDictionaryAsync(g => g.Id, g => g.Name);

        foreach (var (id, name) in changes.GenreNames) names[id] = name;

        var castChanges = credits.GroupBy(e => Id(e, "MovieId"))
            .ToDictionary(g => g.Key, g => g.Sum(e => e.State == EntityState.Added ? 1 : -1));
        var withBudgets = new List<MovieState>();

        foreach (var (id, movie) in movies)
        {
            if (!names.TryGetValue(movie.GenreId, out var genre))
                continue;
            var added = castChanges.GetValueOrDefault(id);
            var changedRuleOrGenre = settingsChanged || genreIds.Contains(movie.GenreId);
            facts.Casts.Add(new(genre, movie.CastSize, added, changedRuleOrGenre));
            if (movie.BudgetId.HasValue && rules.RequiresBudgetCheck(genre)) withBudgets.Add(movie);
        }
        if (withBudgets.Count == 0) return;

        var ids = withBudgets.Select(m => m.BudgetId!.Value).Distinct().ToArray();
        var amounts = await GetBudgetsAsync(ids, budgets);
        var units = amounts.Values.Select(b => b.CurrencyId).Distinct().ToArray();
        var codes = await context.Set<Currencies>().AsNoTracking().Where(c => units.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name);
        foreach (var (id, name) in changes.CurrencyNames) codes[id] = name;

        foreach (var movie in withBudgets)
        {
            if (!amounts.TryGetValue(movie.BudgetId!.Value, out var budget)) continue;
            if (!codes.TryGetValue(budget.CurrencyId, out var code)) continue; // Missing references are checked first.
            facts.Budgets.Add(new(names[movie.GenreId], budget.Amount, code,
                settingsChanged || genreIds.Contains(movie.GenreId) || currencyIds.Contains(budget.CurrencyId)));
        }
    }

    private static void ApplyMovieChanges(Dictionary<int, MovieState> movies, List<EntityEntry> metadata, List<EntityEntry> details)
    {
        foreach (var entry in metadata)
        {
            var id = Id(entry);
            if (entry.State == EntityState.Deleted) movies.Remove(id);
            else if (entry.State == EntityState.Added) movies[id] = new(Id(entry, "GenreId"), null, 0);
            else if (entry.Property("GenreId").IsModified && movies.TryGetValue(id, out var movie))
                movies[id] = movie with { GenreId = Id(entry, "GenreId") };
        }
        // Remove old links first so replacing a details row is independent of tracking order.
        foreach (var entry in details.Where(e => e.State != EntityState.Added))
        {
            var oldId = (int)entry.Property("MovieId").OriginalValue!;
            if (movies.TryGetValue(oldId, out var movie)) movies[oldId] = movie with { BudgetId = null };
        }
        foreach (var entry in details.Where(e => e.State != EntityState.Deleted))
        {
            var id = Id(entry, "MovieId");
            if (movies.TryGetValue(id, out var movie)) movies[id] = movie with { BudgetId = Id(entry, "BudgetId") };
        }
    }

    private async Task<Dictionary<int, BudgetState>> GetBudgetsAsync(int[] ids, List<EntityEntry> budgets)
    {
        var amounts = await context.Set<Budget>().Where(b => ids.Contains(b.Id))
            .Select(b => new { b.Id, b.Amount, b.CurrencyId })
            .ToDictionaryAsync(b => b.Id, b => new BudgetState(b.Amount, b.CurrencyId));
        foreach (var entry in budgets)
        {
            if (!ids.Contains(Id(entry))) continue;
            var stored = amounts.GetValueOrDefault(Id(entry));
            if (stored is null && entry.State != EntityState.Added) continue;
            amounts[Id(entry)] = new(
                Writes(entry, "Amount") ? ((Budget)entry.Entity).Amount : stored!.Amount,
                Writes(entry, "CurrencyId") ? Id(entry, "CurrencyId") : stored!.CurrencyId);
        }
        return amounts;
    }
}
