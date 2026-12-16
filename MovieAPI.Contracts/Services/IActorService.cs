using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;

namespace MovieAPI.Contracts.Services
{
    public interface IActorService
    {
        Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging);

        Task <ActorDTO?> GetActorByIdAsync(int id);

        Task<ServiceResult<ActorDTO>> CreateActorAsync(ActorCreateDTO request);

        Task<ServiceResult<ActorDTO>> UpdateActorAsync(int id, ActorUpdateDTO request);

        Task<ServiceResult<bool>> DeleteActorAsync(int id);

        Task<PagedResult<ActorDTO>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging);

        Task <PagedResult<ActorDTO>> GetActorsByMovieTitleAsync(string title, PagingParameters paging);
        
        Task <PagedResult<ActorDTO>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging);
        
        Task<ServiceResult<bool>> AddActorToMovieAsync(int movieId, int actorId, bool allowExistingAssignment = false);


    }
}
