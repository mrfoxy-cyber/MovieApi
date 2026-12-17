using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Contracts.Repositories;

public interface IActorRepository
{
    Task<ActorDTO?> GetActorAsync(int actorId);
    Task<bool> AnyAsync(int actorId);
    Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging);
    Task<PagedResult<ActorDTO>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging);
    Task<PagedResult<ActorDTO>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging);
    Task<PagedResult<ActorDTO>> GetActorsByMovieTitleAsync(string title, PagingParameters paging);

    // Stage changes only. The creation callback verifies the stored actor after the unit of work saves.
    Func<int, Task<ActorDTO>> StageInsert(ActorWrite request);
    Task<ActorDTO?> StageUpdateAsync(int actorId, ActorWrite request);
    Task StageDeleteAsync(int actorId);
    Task StageActorAssignmentToMovieAsync(int actorId, int movieId);
}
