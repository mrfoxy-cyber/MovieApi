using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Models;
using MovieAPI.Core.Rules;
using MovieAPI.Core.Snapshots;
using MovieAPI.Data.ChangeTracking;
using MovieAPI.Data.Extensions;

namespace MovieAPI.Data.Repositories;

/// <summary>Stream only the saved facts requested by the business layer, before commit.</summary>
internal sealed class MovieLimitCheck(MovieContext context, IBusinessRuleValidator rules)
{
    private sealed record Candidate
    {
        public required int MovieId { get; init; }
        public required int GenreId { get; init; }
        public required string Genre { get; init; }
        public int? CastSize { get; init; }
        public int? CurrencyId { get; init; }
        public decimal? Amount { get; init; }
        public string? Currency { get; init; }
    }

    public async Task ValidateAsync(MovieLimitPlan plan, TrackedChanges keys, BusinessRuleSettings settings)
    {
        var increased = plan.IncreasedCasts.Select(keys.Resolve<MovieMetadata>).ToHashSet();
        // A new lookup affects only rows in this save. Its generated key identifies a lookup
        // conflict without requesting a catalog check for an unreferenced insert.
        var changedGenres = plan.GenreIds.Concat(plan.AddedGenres.Select(keys.Resolve<Genre>)).ToHashSet();
        var changedCurrencies = plan.CurrencyIds.Concat(plan.AddedCurrencies.Select(keys.Resolve<Currencies>)).ToHashSet();
        var errors = new HashSet<ValidationError>();
        var candidates = Candidates(plan, keys, increased)
            .WhereAny(ProjectFacts(settings), plan.ActiveRules)
            .TagWith("Movie limit snapshots");
        await foreach (var row in candidates.AsAsyncEnumerable())
        {
            var genreChanged = changedGenres.Contains(row.GenreId);
            var budget = row.Amount is decimal amount ? new MovieBudgetSnapshot(amount, row.Currency!) : null;
            var movie = new MovieLimitSnapshot(row.MovieId, row.Genre, row.CastSize, budget);
            if (row.CastSize.HasValue &&
                rules.ValidateCast(settings, movie, increased.Contains(row.MovieId), plan.AllCasts || genreChanged) is { } cast)
                errors.Add(cast);
            var currencyChanged = row.CurrencyId is int id && changedCurrencies.Contains(id);
            if (budget is not null &&
                rules.ValidateBudget(settings, movie, plan.AllBudgets || genreChanged || currencyChanged) is { } error)
                errors.Add(error);
        }
        errors.ThrowIfAny();
    }

    private static Expression<Func<Candidate, MovieLimitFacts>> ProjectFacts(BusinessRuleSettings settings) =>
        row => new MovieLimitFacts
        {
            // Ignore case but preserve character width. DATALENGTH includes trailing spaces in nvarchar.
            IsDocumentary = EF.Functions.Collate(row.Genre, "Latin1_General_100_CI_AS_KS_WS") == Genre.Documentary &&
                EF.Functions.DataLength(row.Genre) == Genre.Documentary.Length * sizeof(char),
            CastSize = row.CastSize,
            Budget = row.Amount,
            MaxActors = settings.MaxActorsPerDocumentary,
            MaxBudget = settings.MaxDocumentaryBudget
        };

    private IQueryable<Candidate> Candidates(MovieLimitPlan plan, TrackedChanges keys, HashSet<int> increased)
    {
        var movieIds = plan.MovieIds.ToArray();
        var genreIds = plan.GenreIds.ToArray();
        var details = plan.DetailsIds.Select(keys.Resolve<MovieDetails>).ToArray();
        var budgets = plan.BudgetIds.Select(keys.Resolve<Budget>).ToArray();
        var currencies = plan.CurrencyIds.ToArray();

        // A save can touch the cast of one movie and the budget of another.
        // Null measurements keep each rule scoped to the movies it affects.
        return from m in context.MovieMetadata.AsNoTracking()
               let both = movieIds.Contains(m.Id) || genreIds.Contains(m.GenreId)
               let cast = plan.CheckCast && (both || plan.AllCasts || increased.Contains(m.Id))
               let budget = plan.CheckBudget && m.Details != null &&
                   (both || plan.AllBudgets || details.Contains(m.Details.Id) ||
                    budgets.Contains(m.Details.BudgetId) || currencies.Contains(m.Details.Budget.CurrencyId))
               where cast || budget
               select new Candidate
               {
                   MovieId = m.Id, GenreId = m.GenreId, Genre = m.Genre.Name,
                   CastSize = cast ? m.Actors.Count : null,
                   // Guard navigation access directly so EF drops the joins for cast-only saves.
                   CurrencyId = plan.CheckBudget && budget ? m.Details!.Budget.CurrencyId : null,
                   Amount = plan.CheckBudget && budget ? m.Details!.Budget.Amount : null,
                   Currency = plan.CheckBudget && budget ? m.Details!.Budget.Currency.Name : null
               };
    }
}
