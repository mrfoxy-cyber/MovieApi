using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.Repositories;

internal sealed partial class PendingChangesReader
{
    private readonly RelationshipPlan changes = plan.Relationships;

    public async Task<RelationshipFacts> ReadRelationshipsAsync()
    {
        var (movieHasDetails, budgetHasOwner) = await ReadDetailsAsync();
        return new RelationshipFacts
        {
            MovieHasDetails = movieHasDetails,
            BudgetHasOwner = budgetHasOwner,
            TitleExists = !changes.Titles.IsEmpty && await ReadTitlesAsync(),
            CreditExists = !changes.Membership.IsEmpty && await ReadCastMembershipAsync(),
            ActorsWithMovies = await ReadActorDeletionsAsync(),
            GenresWithMovies = await ReadGenreDeletionsAsync()
        };
    }

    private Task<bool> ReadTitlesAsync()
    {
        var titles = changes.Titles.Select(e => e.Title).ToArray();
        var replaced = changes.Titles.Select(e => e.MovieId).Concat(changes.DeletedMovies).ToArray();
        return context.MovieMetadata.AnyAsync(m => !replaced.Contains(m.Id) && titles.Contains(m.Title));
    }

    /// <summary>One read checks both owners. A partial edit replaces only the key it writes.</summary>
    private async Task<(bool Movie, bool Budget)> ReadDetailsAsync()
    {
        if (changes.Details.IsEmpty) return default;
        var movies = changes.Details.Select(d => d.MovieId).OfType<int>().Where(id => id > 0).ToArray();
        var budgets = changes.Details.Select(d => d.BudgetId).OfType<int>().Where(id => id > 0).ToArray();
        if (movies.Length == 0 && budgets.Length == 0) return default;

        var deleted = changes.DeletedDetails;
        var moved = changes.Details.Where(d => d.MovieId.HasValue).Select(d => d.DetailsId).Concat(deleted).ToArray();
        var reassigned = changes.Details.Where(d => d.BudgetId.HasValue).Select(d => d.DetailsId).Concat(deleted).ToArray();
        var owners = await context.Set<MovieDetails>().Select(d => new
            {
                Movie = movies.Contains(d.MovieId) && !moved.Contains(d.Id),
                Budget = budgets.Contains(d.BudgetId) && !reassigned.Contains(d.Id)
            })
            .Where(d => d.Movie || d.Budget).Distinct().ToArrayAsync();
        return (owners.Any(d => d.Movie), owners.Any(d => d.Budget));
    }

    /// <summary>Check exact credit pairs in SQL. One match suffices for the duplicate-credit error.</summary>
    private Task<bool> ReadCastMembershipAsync()
    {
        var pairs = JsonSerializer.Serialize(changes.Membership);
        return context.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM OPENJSON({pairs}) WITH (MovieId int, ActorId int) p
            JOIN dbo.MovieActor c ON c.MovieId = p.MovieId AND c.ActorId = p.ActorId
            """).AnyAsync();
    }

    private async Task<ImmutableArray<int>> ReadActorDeletionsAsync()
    {
        var actors = ImmutableArray.CreateBuilder<int>();
        foreach (var actorId in changes.DeletedActors)
        {
            var removed = changes.RemovedCredits.Where(c => c.ActorId == actorId).Select(c => c.MovieId)
                .Concat(changes.DeletedMovies).ToArray();
            if (await context.MovieMetadata.AnyAsync(m => !removed.Contains(m.Id) && m.Actors.Any(a => a.Id == actorId)))
                actors.Add(actorId);
        }
        return actors.ToImmutable();
    }

    private async Task<ImmutableArray<int>> ReadGenreDeletionsAsync()
    {
        var ids = changes.DeletedGenres;
        if (ids.IsEmpty) return [];
        var replaced = changes.Genres.Select(g => g.MovieId).Concat(changes.DeletedMovies).ToArray();
        var genres = ids.ToArray();
        return [.. await context.MovieMetadata.Where(m => genres.Contains(m.GenreId) && !replaced.Contains(m.Id))
            .Select(m => m.GenreId).Distinct().ToArrayAsync()];
    }
}
