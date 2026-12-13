using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Data.Extensions;

namespace MovieAPI.Data.Repositories;

public class ActorRepository(MovieContext context) : IActorRepository
{
    // ActorDTO maps directly to the read-only SQL view; tracked tables are used only for writes.
    public Task<ActorDTO?> GetActorAsync(int actorId) =>
        context.ActorView.SingleOrDefaultAsync(actor => actor.Id == actorId);

    public Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging) =>
        context.ActorView.OrderBy(actor => actor.Id).ToPagedResultAsync(paging);

    public Task<PagedResult<ActorDTO>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging) =>
        context.ActorView
            .Where(actor => actor.BirthDate.HasValue && actor.BirthDate.Value.Year == birthYear)
            .OrderBy(actor => actor.Id).ToPagedResultAsync(paging);

    public Task<PagedResult<ActorDTO>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging) =>
        context.ActorView
            .Where(actor => context.Actor.Any(stored => stored.Id == actor.Id &&
                stored.Movies.Any(movie => movie.Id == movieId)))
            .OrderBy(actor => actor.Id).ToPagedResultAsync(paging);

    public Task<PagedResult<ActorDTO>> GetActorsByMovieTitleAsync(string title, PagingParameters paging) =>
        context.ActorView
            .Where(actor => context.Actor.Any(stored => stored.Id == actor.Id &&
                stored.Movies.Any(movie => movie.Title == title)))
            .OrderBy(actor => actor.Id).ToPagedResultAsync(paging);

    public Task<bool> HasMoviesAsync(int actorId) =>
        context.Actor.AnyAsync(actor => actor.Id == actorId && actor.Movies.Any());

    public Func<int, Task<ActorDTO>> StageInsert(ActorDTO request)
    {
        // Ignore the request ID: SQL generates identities for both stored rows.
        var actor = new Actor
        {
            StageName = request.StageName,
            Person = new Person
            {
                Name = request.Name,
                LastName = request.LastName,
                BirthDate = request.BirthDate ?? default
            }
        };
        context.Actor.Add(actor);
        return savedEntries => VerifyCreatedActorAsync(actor, savedEntries);
    }

    private async Task<ActorDTO> VerifyCreatedActorAsync(Actor actor, int savedEntries)
    {
        // The assignment requires both stored rows to be inserted and verified.
        if (savedEntries != 2)
            throw new InvalidOperationException($"Expected 2 saved entries, but EF reported {savedEntries}.");

        // Read fresh values inside the interceptor's transaction, after SaveChangesAsync.
        var stored = await context.Actor.AsNoTracking().Include(item => item.Person)
            .SingleOrDefaultAsync(item => item.Id == actor.Id);

        if (stored is null || stored.StageName != actor.StageName || stored.Person.Id != actor.Person.Id ||
            stored.Person.Name != actor.Person.Name || stored.Person.LastName != actor.Person.LastName ||
            stored.Person.BirthDate != actor.Person.BirthDate)
            throw new InvalidOperationException(
                "The created actor could not be found in the database or database actor does not match up.");

        return ToDto(stored);
    }

    public async Task<ActorDTO?> StageUpdateAsync(int actorId, ActorDTO request)
    {
        var actor = await context.Actor.Include(item => item.Person)
            .SingleOrDefaultAsync(item => item.Id == actorId);
        if (actor is null) return null;

        actor.StageName = request.StageName;
        actor.Person.Name = request.Name;
        actor.Person.LastName = request.LastName;
        actor.Person.BirthDate = request.BirthDate ?? default;
        return ToDto(actor);
    }

    public async Task StageDeleteAsync(int actorId)
    {
        var actor = await context.Actor.SingleAsync(item => item.Id == actorId);
        // Keep the Person: it may also be a reviewer or another actor identity.
        context.Actor.Remove(actor);
    }

    public async Task StageActorAssignmentToMovieAsync(int actorId, int movieId)
    {
        var actor = await context.Actor.Include(item => item.Movies)
            .SingleAsync(item => item.Id == actorId);
        var movie = await context.MovieMetadata.SingleAsync(item => item.Id == movieId);
        if (!actor.Movies.Any(assigned => assigned.Id == movieId))
            actor.Movies.Add(movie);
    }

    private static ActorDTO ToDto(Actor actor) => new()
    {
        Id = actor.Id,
        StageName = actor.StageName,
        Name = actor.Person.Name,
        LastName = actor.Person.LastName,
        BirthDate = actor.Person.BirthDate == default ? null : actor.Person.BirthDate
    };
}
