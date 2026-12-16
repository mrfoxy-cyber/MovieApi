using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

internal sealed partial class BusinessRuleValidator
{
    private sealed record MovieState(int GenreId, int? BudgetId, int CastSize);
    private sealed record BudgetState(decimal Amount, int CurrencyId);

    private async Task ValidateDocumentariesAsync(PendingChanges changes, BusinessRuleSettings settings)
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
            m.Id, m.GenreId, BudgetId = m.Details == null ? (int?)null : m.Details.BudgetId,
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
        var documentaries = new List<MovieState>();
        foreach (var (id, movie) in movies)
        {
            if (!names.TryGetValue(movie.GenreId, out var genre) || !BusinessRuleSettings.IsDocumentary(genre))
                continue;
            var added = castChanges.GetValueOrDefault(id);
            var changedRuleOrGenre = settingsChanged || genreIds.Contains(movie.GenreId);
            ValidateCast(movie, genre, added, changedRuleOrGenre, settings);
            if (movie.BudgetId.HasValue) documentaries.Add(movie);
        }
        if (documentaries.Count == 0) return;

        var ids = documentaries.Select(m => m.BudgetId!.Value).Distinct().ToArray();
        var amounts = await GetBudgetsAsync(ids, budgets);
        var units = amounts.Values.Select(b => b.CurrencyId).Distinct().ToArray();
        var codes = await context.Set<Currencies>().AsNoTracking().Where(c => units.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name);
        foreach (var (id, name) in changes.CurrencyNames) codes[id] = name;

        // BR-006 start
        foreach (var movie in documentaries)
        {
            if (!amounts.TryGetValue(movie.BudgetId!.Value, out var budget)) continue;
            if (settings.GetBudgetLimit(names[movie.GenreId]) is not decimal limit || budget.Amount <= limit)
                continue;
            var message = ErrorMessages.DocumentaryBudgetLimitExceeded(codes[budget.CurrencyId], limit);
            if (settingsChanged || genreIds.Contains(movie.GenreId) || currencyIds.Contains(budget.CurrencyId))
                throw new BusinessRuleConflictException(message);
            throw new BusinessRuleValidationException(message, nameof(MovieDTO.BudgetAmount));
        }
        // BR-006 finish
    }

    private static void ValidateCast(MovieState movie, string genre, int added, bool changedRuleOrGenre,
        BusinessRuleSettings settings)
    {
        // BR-005 start
        if (settings.GetCastLimit(genre) is not int limit || movie.CastSize + added <= limit) return;
        if (added > 0) throw new BusinessRuleConflictException(ErrorMessages.GenreActorLimitReached(genre, limit));
        if (changedRuleOrGenre) throw new BusinessRuleConflictException(ErrorMessages.DocumentaryActorLimitReached(limit));
        throw new BusinessRuleValidationException(ErrorMessages.DocumentaryActorLimitReached(limit), nameof(MovieDTO.GenreId));
        // BR-005 finish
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
