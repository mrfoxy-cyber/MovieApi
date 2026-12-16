using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Data.Extensions;

using MovieAPI.Core.Errors;

namespace MovieAPI.Data.Repositories;

/// <summary>Reads actors from the SQL view and stages writes against the actor, person and cast tables.</summary>
/// <remarks>
/// A person can appear under several stage names. The view combines each actor ID and stage name
/// with the shared personal details, so the same identity appears in searches and movie casts.
/// Writes load the underlying entities so EF can track which row owns each change.
/// </remarks>
public class ActorRepository(MovieContext context) : IActorRepository
{
    /// <summary>Look up the credited identity by actor ID. A person ID could match several stage names.</summary>
    public Task<ActorDTO?> GetActorAsync(int actorId) =>
        context.ActorView.SingleOrDefaultAsync(actor => actor.Id == actorId);

    /// <summary>Order by the unique actor ID so actors with identical names have a stable position across pages.</summary>
    public Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging) =>
        context.ActorView.OrderBy(actor => actor.Id).ToPagedResultAsync(paging);

    /// <summary>Exclude unknown birth dates before comparing years so a missing date cannot match a year filter.</summary>
    public Task<PagedResult<ActorDTO>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging) =>
        context.ActorView
            .Where(actor => actor.BirthDate.HasValue && actor.BirthDate.Value.Year == birthYear)
            .OrderBy(actor => actor.Id).ToPagedResultAsync(paging);

    /// <summary>Test membership through the cast relationship while projecting names from the actor view.</summary>
    /// <remarks>The existence check keeps one result per actor without loading each actor's filmography.</remarks>
    public Task<PagedResult<ActorDTO>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging) =>
        context.ActorView
            .Where(actor => context.Actor.Any(stored => stored.Id == actor.Id &&
                stored.Movies.Any(movie => movie.Id == movieId)))
            .OrderBy(actor => actor.Id).ToPagedResultAsync(paging);

    /// <summary>Match the stored movie title in the cast query so resolving the movie ID needs no separate round trip.</summary>
    public Task<PagedResult<ActorDTO>> GetActorsByMovieTitleAsync(string title, PagingParameters paging) =>
        context.ActorView
            .Where(actor => context.Actor.Any(stored => stored.Id == actor.Id &&
                stored.Movies.Any(movie => movie.Title == title)))
            .OrderBy(actor => actor.Id).ToPagedResultAsync(paging);

    /// <summary>Stage a new actor and person as one graph so EF can connect their database-generated keys.</summary>
    /// <returns>A callback that checks the stored rows after the unit of work saves them.</returns>
    public Func<int, Task<ActorDTO>> StageInsert(ActorWrite request)
    {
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

    /// <summary>Verify that the save wrote exactly two entries and that both rows contain the requested values.</summary>
    /// <remarks>
    /// A tracked query could return the objects we just submitted. The extra untracked read checks what SQL
    /// actually stored while rollback is still possible. The count assumes this save contains only this pair.
    /// </remarks>
    private async Task<ActorDTO> VerifyCreatedActorAsync(Actor actor, int savedEntries)
    {
        if (savedEntries != 2)
            throw new InvalidOperationException($"Expected 2 saved entries, but EF reported {savedEntries}.");

        var stored = await context.Actor.AsNoTracking().Include(item => item.Person)
            .SingleOrDefaultAsync(item => item.Id == actor.Id);

        if (stored is null || stored.StageName != actor.StageName || stored.Person.Id != actor.Person.Id ||
            stored.Person.Name != actor.Person.Name || stored.Person.LastName != actor.Person.LastName ||
            stored.Person.BirthDate != actor.Person.BirthDate)
            throw new InvalidOperationException(
                "The created actor could not be found in the database or database actor does not match up.");

        return ToDto(stored);
    }

    /// <summary>Update the stage name on the actor and the biographical fields on the linked person.</summary>
    /// <remarks>A name correction reaches other identities and reviews for that person. Their stage names stay independent.</remarks>
    public async Task<ActorDTO?> StageUpdateAsync(int actorId, ActorWrite request)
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

    /// <summary>Remove only the acting identity. The person may still be a reviewer or use another stage name.</summary>
    public async Task StageDeleteAsync(int actorId)
    {
        var actor = await context.Actor.SingleAsync(item => item.Id == actorId);
        context.Actor.Remove(actor);
    }

    /// <summary>Link existing rows through the tracked movie collection so EF stages a cast entry for validation.</summary>
    /// <remarks>Loading the actor's current credits costs more as the filmography grows, but allows a local duplicate check before adding the link.</remarks>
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
