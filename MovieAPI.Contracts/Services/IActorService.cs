using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Contracts.Services
{
    public interface IActorService
    {
        Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging);

        Task <ActorDTO?> GetActorByIdAsync(int id);

        Task<ServiceResult<ActorDTO>> CreateActorAsync(ActorWriteDTO actorWriterDto);

        Task<ActorDTO?> UpdateActorAsync(int id, ActorWriteDTO actorWriterDto);

        Task<DeleteActorResult> DeleteActorAsync(int id);

        Task<PagedResult<ActorDTO>> GetActorsByMovieIdAsync(int movieId, PagingParameters paging);

        Task <PagedResult<ActorDTO>> GetActorsByMovieTitleAsync(string title, PagingParameters paging);
        
        Task <PagedResult<ActorDTO>> GetActorsByBirthYearAsync(int birthYear, PagingParameters paging);
        
        Task<ServiceResult<bool>> AddActorToMovieAsync(int movieId, int actorId, bool allowExistingAssignment = false);


    }
}
