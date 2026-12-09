using MovieAPI.Core.DTOs;

using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Contracts.Services
{
    public interface IActorService
    {
        Task<IEnumerable<ActorDTO>> GetAllActorsAsync();

        Task <ActorDTO?> GetActorByIdAsync(int id);

        Task <ActorDTO> CreateActorAsync(ActorWriteDTO actorWriterDto);

        Task<ActorDTO?> UpdateActorAsync(int id, ActorWriteDTO actorWriterDto);

        Task<DeleteActorResult> DeleteActorAsync(int id);

        Task<IEnumerable<ActorDTO>> GetActorsByMovieIdAsync(int movieId);

        Task <IEnumerable<ActorDTO>> GetActorsByMovieTitleAsync(string title);
        
        Task <IEnumerable<ActorDTO>> GetActorsByBirthYearAsync(int birthYear);
        
        Task<ServiceResult<bool>> AddActorToMovieAsync(int movieId, int actorId);


    }
}
