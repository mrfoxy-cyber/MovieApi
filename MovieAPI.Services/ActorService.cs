using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;

using MovieAPI.Core.Errors;
using MovieAPI.Services.BusinessRules;

namespace MovieAPI.Services;

/// <summary>Coordinates actor identities and the credits that link them to movies.</summary>
/// <remarks>
/// A credit belongs to a particular acting identity. Two stage names can share one person and still
/// have different filmographies. Reads use actor IDs throughout. Writes run through the interceptor
/// so an assignment check and the resulting change share a transaction.
/// </remarks>
internal sealed class ActorService(IUnitOfwork unitOfWork) : IActorService
{
    public Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging) =>
        unitOfWork.Actors.GetAllActorsAsync(paging);

    public Task<ActorDTO?> GetActorByIdAsync(int id) => unitOfWork.Actors.GetActorAsync(id);

    public Task<PagedResult<ActorDTO>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging) =>
        unitOfWork.Actors.GetActorsByBirthYearAsync(birthYear, paging);

    public Task<PagedResult<ActorDTO>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging) =>
        unitOfWork.Actors.GetActorsByMovieIdAsync(movieId, paging);

    /// <summary>Trim the title before the repository compares it with the stored movie title. This keeps surrounding whitespace out of the lookup.</summary>
    public Task<PagedResult<ActorDTO>> GetActorsByMovieTitleAsync(string title, PagingParameters paging) =>
        unitOfWork.Actors.GetActorsByMovieTitleAsync(title.Trim(), paging);

    /// <summary>Check both ends of a credit while the unit of work holds the movie lock.</summary>
    /// <remarks>
    /// The API treats a duplicate credit as a conflict. Callers that set <c>allowExistingAssignment</c>
    /// can safely repeat an assignment without inserting another link. The final cast limit belongs
    /// to the validator because several new credits can be staged together.
    /// </remarks>
    [UnitOfWork]
    public async Task<ServiceResult<bool>> AddActorToMovieAsync(int movieId, int actorId, bool allowExistingAssignment)
    {
        var membership = await unitOfWork.Movies.GetForCastAssignmentAsync(movieId, actorId);
        if (membership is null)
            return ServiceResult<bool>.NotFound(ErrorMessages.MovieNotFound);

        if (ActorRules.CheckAssignment(membership.Value) is { } duplicate)
            return allowExistingAssignment
                ? ServiceResult<bool>.Success(true)
                : ServiceResult<bool>.Failure(duplicate);

        if (!await unitOfWork.Actors.AnyAsync(actorId))
            return ServiceResult<bool>.NotFound(ErrorMessages.ActorNotFound);

        await unitOfWork.Actors.StageActorAssignmentToMovieAsync(actorId, movieId);
        return ServiceResult<bool>.Success(true);
    }

    /// <summary>Defer verification until the actor and person have generated IDs. A failed verification can still roll back both inserts.</summary>
    [UnitOfWork]
    public Task<ServiceResult<ActorDTO>> CreateActorAsync(ActorCreateDTO request)
    {
        var verifyAfterSave = unitOfWork.Actors.StageInsert(
            new ActorWrite(request.Name, request.LastName, request.BirthDate, request.StageName));
        return Task.FromResult(ServiceResult<ActorDTO>.SuccessAfterSave(verifyAfterSave));
    }

    /// <summary>Return a distinct outcome for a missing actor, a successful deletion or an actor still credited in a movie.</summary>
    /// <remarks>Remaining credits produce a conflict during save validation.</remarks>
    [UnitOfWork]
    public async Task<ServiceResult<bool>> DeleteActorAsync(int id)
    {
        if (await unitOfWork.Actors.GetActorAsync(id) is null)
            return ServiceResult<bool>.NotFound(ErrorMessages.ActorNotFound);

        await unitOfWork.Actors.StageDeleteAsync(id);
        return ServiceResult<bool>.Success(true);
    }

    /// <summary>Update the stage name and personal details together so a rejected name change cannot leave a partial update.</summary>
    [UnitOfWork]
    public async Task<ServiceResult<ActorDTO>> UpdateActorAsync(int id, ActorUpdateDTO request)
    {
        var actor = await unitOfWork.Actors.StageUpdateAsync(id,
            new ActorWrite(request.Name, request.LastName, request.BirthDate, request.StageName));
        return actor is null ? ServiceResult<ActorDTO>.NotFound(ErrorMessages.ActorNotFound)
            : ServiceResult<ActorDTO>.Success(actor);
    }
}
