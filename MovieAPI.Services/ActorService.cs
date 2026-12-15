using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

internal sealed class ActorService(IUnitOfwork unitOfWork) : IActorService
{
    public Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging) =>
        unitOfWork.Actors.GetAllActorsAsync(paging);

    public Task<ActorDTO?> GetActorByIdAsync(int id) => unitOfWork.Actors.GetActorAsync(id);

    public Task<PagedResult<ActorDTO>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging) =>
        unitOfWork.Actors.GetActorsByBirthYearAsync(birthYear, paging);

    public Task<PagedResult<ActorDTO>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging) =>
        unitOfWork.Actors.GetActorsByMovieIdAsync(movieId, paging);

    public Task<PagedResult<ActorDTO>> GetActorsByMovieTitleAsync(string title, PagingParameters paging) =>
        unitOfWork.Actors.GetActorsByMovieTitleAsync(title.Trim(), paging);

    [UnitOfWork]
    public async Task<ServiceResult<bool>> AddActorToMovieAsync(int movieId, int actorId, bool allowExistingAssignment)
    {
        // The repository locks this movie for the transaction, including the cast-limit check.
        var movie = await unitOfWork.Movies.GetForCastAssignmentAsync(movieId);
        if (movie is null)
            return ServiceResult<bool>.Failure(ServiceError.NotFound, ErrorMessages.MovieNotFound);

        var actor = await unitOfWork.Actors.GetActorAsync(actorId);
        if (actor is null)
            return ServiceResult<bool>.Failure(ServiceError.NotFound, ErrorMessages.ActorNotFound);

        // BR-002 start
        // BR-002 notes: A repeated assignment can succeed without inserting another row.
        if (movie.Actors.Any(assignedActor => assignedActor.Id == actorId))
            return allowExistingAssignment
                ? ServiceResult<bool>.Success(true)
                : ServiceResult<bool>.Failure(ServiceError.Conflict, ErrorMessages.ActorAlreadyAssigned);
        // BR-002 finish

        // BR-005 start
        // BR-005 notes: We count the cast before adding the new actor, so 10 means full.
        if (string.Equals(movie.Genre, "Documentary", StringComparison.OrdinalIgnoreCase) && movie.Actors.Count >= 10)
            return ServiceResult<bool>.Failure(ServiceError.Conflict,
                ErrorMessages.GenreActorLimitReached(movie.Genre));
        // BR-005 finish

        await unitOfWork.Actors.StageActorAssignmentToMovieAsync(actorId, movieId);
        return ServiceResult<bool>.Success(true);
    }

    [UnitOfWork]
    public Task<ServiceResult<ActorDTO>> CreateActorAsync(ActorDTO request)
    {
        var verifyAfterSave = unitOfWork.Actors.StageInsert(request);
        return Task.FromResult(ServiceResult<ActorDTO>.SuccessAfterSave(verifyAfterSave));
    }

    [UnitOfWork]
    public async Task<DeleteActorResult> DeleteActorAsync(int id)
    {
        if (await unitOfWork.Actors.GetActorAsync(id) is null)
            return DeleteActorResult.NotFound;

        // BR-009 start
        if (await unitOfWork.Actors.HasMoviesAsync(id))
            return DeleteActorResult.HasMovies;
        // BR-009 finish

        await unitOfWork.Actors.StageDeleteAsync(id);
        return DeleteActorResult.Deleted;
    }

    [UnitOfWork]
    public Task<ActorDTO?> UpdateActorAsync(int id, ActorDTO request) =>
        unitOfWork.Actors.StageUpdateAsync(id, request);
}
