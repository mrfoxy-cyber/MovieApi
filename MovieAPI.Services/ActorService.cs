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

        if (movie.Actors.Any(assignedActor => assignedActor.Id == actorId))
            return allowExistingAssignment
                ? ServiceResult<bool>.Success(true)
                : ServiceResult<bool>.Failure(ServiceError.Conflict, ErrorMessages.ActorAlreadyAssigned);

        if (string.Equals(movie.Genre, "Documentary", StringComparison.OrdinalIgnoreCase) && movie.Actors.Count >= 10)
            return ServiceResult<bool>.Failure(ServiceError.Conflict,
                ErrorMessages.GenreActorLimitReached(movie.Genre));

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

        if (await unitOfWork.Actors.HasMoviesAsync(id))
            return DeleteActorResult.HasMovies;

        await unitOfWork.Actors.StageDeleteAsync(id);
        return DeleteActorResult.Deleted;
    }

    [UnitOfWork]
    public Task<ActorDTO?> UpdateActorAsync(int id, ActorDTO request) =>
        unitOfWork.Actors.StageUpdateAsync(id, request);
}
