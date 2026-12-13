using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;

namespace MovieAPI.Core.DomainContracts;

public interface IActorRepository
{
    Task<ActorDTO?> GetActorAsync(int actorId);
    Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging);
    Task<PagedResult<ActorDTO>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging);
    Task<PagedResult<ActorDTO>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging);
    Task<PagedResult<ActorDTO>> GetActorsByMovieTitleAsync(string title, PagingParameters paging);
    Task<bool> HasMoviesAsync(int actorId);

    // Stage changes only. The creation callback verifies the stored actor after the interceptor saves.
    Func<int, Task<ActorDTO>> StageInsert(ActorDTO request);
    Task<ActorDTO?> StageUpdateAsync(int actorId, ActorDTO request);
    Task StageDeleteAsync(int actorId);
    Task StageActorAssignmentToMovieAsync(int actorId, int movieId);
}
