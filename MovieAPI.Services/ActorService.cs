using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;

namespace MovieAPI.Services
{
    public class ActorService : IActorService
    {
        private readonly IUnitOfwork _unitOfWork;

        public ActorService(IUnitOfwork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<IEnumerable<ActorDTO>> GetAllActorsAsync()
        {
            var actors = await _unitOfWork.Actors.GetAllActorsAsync();

            return actors.Select(actor => new ActorDTO
            {
                Id = actor.Id,
                Name = actor.Person.Name,
                LastName = actor.Person.LastName,
                BirthYear = actor.Person.BirthDate == default
                    ? null
                    : actor.Person.BirthDate.Year
            }).ToList();
        }

        Task IActorService.AddActorToMovieAsync(int movieId, int actorId)
        {
            throw new NotImplementedException();
        }

        async Task<ActorDTO> IActorService.CreateActorAsync(ActorWriteDTO actorWriterDto)
        {
            var actor = new Actor
            {
                StageName = actorWriterDto.StageName,
                Person = new Person
                {
                    Name = actorWriterDto.Name,
                    LastName = actorWriterDto.LastName,
                    BirthDate = actorWriterDto.BirthDate ?? default
                }
            };

            _unitOfWork.Actors.StageActorAddition(actor);


            var savedEntries = await _unitOfWork.SaveChangesAsync();

            if (savedEntries != 2)
            {
                throw new InvalidOperationException(
                    $"Expected 2 saved entries, but EF reported {savedEntries}.");
            }

            var actorInDatabase = await _unitOfWork.Actors.GetActorForVerificationAsync(actor.Id);

            if (actorInDatabase == null || actorInDatabase.Id != actor.Id || actorInDatabase.Person.Id != actor.Person.Id ||
                actorInDatabase.Person.Name != actor.Person.Name || actorInDatabase.Person.LastName != actor.Person.LastName ||
                actorInDatabase.Person.BirthDate != actor.Person.BirthDate)
            {
                throw new InvalidOperationException(
                    "The created actor could not be found in the database or database actor does not match up.");
            }

            return new ActorDTO
            {
                Id = actor.Id,
                Name = actor.Person.Name,
                LastName = actor.Person.LastName,
                BirthYear = actor.Person.BirthDate == default
                    ? null
                    : actor.Person.BirthDate.Year
            };
        }

        Task<bool> IActorService.DeleteActorAsync(int id)
        {
            throw new NotImplementedException();
        }

        Task<ActorDTO?> IActorService.GetActorByIdAsync(int id)
        {
            throw new NotImplementedException();
        }

        Task<IEnumerable<ActorDTO>> IActorService.GetActorsByBirthYearAsync(int birthYear)
        {
            throw new NotImplementedException();
        }

        Task<IEnumerable<ActorDTO>> IActorService.GetActorsByMovieIdAsync(int movieId)
        {
            throw new NotImplementedException();
        }

        Task<IEnumerable<ActorDTO>> IActorService.GetActorsByMovieTitleAsync(string title)
        {
            throw new NotImplementedException();
        }

        Task<ActorDTO> IActorService.UpdateActorAsync(int id, ActorWriteDTO actorWriterDto)
        {
            throw new NotImplementedException();
        }
    }
}
