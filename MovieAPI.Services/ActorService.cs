using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Services
{
    public class ActorService : IActorService
    {
        private readonly IUnitOfwork _unitOfWork;
        private readonly IPersonService _personService;

        public ActorService(IUnitOfwork unitOfWork, IPersonService personService)
        {
            _unitOfWork = unitOfWork;
            _personService = personService;
        }

        public async Task<PagedResult<ActorDTO>> GetAllActorsAsync(PagingParameters paging)
        {
            var actorsPage = await _unitOfWork.Actors.GetAllActorsAsync(paging);

            var actorsDTOs = actorsPage.Items.Select(DtoMapper.ToActorDTO).ToList();

            return new PagedResult<ActorDTO>(
                actorsDTOs,
                actorsPage.TotalItems,
                actorsPage.CurrentPage,
                actorsPage.PageSize
                );
            
        }

        Task<ServiceResult<bool>> IActorService.AddActorToMovieAsync(int movieId, int actorId, bool allowExistingAssignment)
            => _unitOfWork.ExecuteInTransactionAsync(() => AssignActorAsync(movieId, actorId, allowExistingAssignment));

        private async Task<ServiceResult<bool>> AssignActorAsync(int movieId, int actorId, bool allowExistingAssignment)
        {
            var movie = await _unitOfWork.Movies.GetForCastAssignmentAsync(movieId);
            if (movie is null)
            {
                return ServiceResult<bool>.Failure(ServiceError.NotFound, "The movie does not exist.");
            }

            var actor = await _unitOfWork.Actors.GetActorWithMoviesAsync(actorId);
            if (actor is null)
            {
                return ServiceResult<bool>.Failure(ServiceError.NotFound, "The actor does not exist.");
            }

            if (actor.Movies.Any(assignedMovie => assignedMovie.Id == movieId))
            {
                if (allowExistingAssignment)
                {
                    return ServiceResult<bool>.Success(true);
                }

                return ServiceResult<bool>.Failure(ServiceError.Conflict,
                    "The actor is already assigned to this movie.");
            }

            if (movie.CastLimit is int limit && movie.Actors.Count >= limit)
            {
                return ServiceResult<bool>.Failure(
                    ServiceError.Conflict,
                    $"A movie in the '{movie.Genre.Name}' genre can have at most {limit} actors.");
            }

            _unitOfWork.Actors.StageActorAssignmentToMovie(actor, movie);
            await _unitOfWork.SaveChangesAsync();
            return ServiceResult<bool>.Success(true);
        }

        Task<ActorDTO> IActorService.CreateActorAsync(ActorWriteDTO actorWriterDto)
            => _unitOfWork.ExecuteInTransactionAsync(async () =>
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

                if (actorInDatabase == null || actorInDatabase.Id != actor.Id || actorInDatabase.StageName != actor.StageName || actorInDatabase.Person.Id != actor.Person.Id ||
                    actorInDatabase.Person.Name != actor.Person.Name || actorInDatabase.Person.LastName != actor.Person.LastName ||
                    actorInDatabase.Person.BirthDate != actor.Person.BirthDate)
                {
                    throw new InvalidOperationException(
                        "The created actor could not be found in the database or database actor does not match up.");
                }

                return DtoMapper.ToActorDTO(actor);
            });

        Task<DeleteActorResult> IActorService.DeleteActorAsync(int id)
            => _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                var actor = await _unitOfWork.Actors.GetActorWithMoviesAsync(id);

                if (actor is null)
                {
                    return DeleteActorResult.NotFound;
                }

                if (actor.Movies.Any())
                {
                    return DeleteActorResult.HasMovies;
                }

                // Only marks the Actor for deletion in memory; its Person is kept.
                _unitOfWork.Actors.MarkActorForDeletion(actor);

                await _unitOfWork.SaveChangesAsync();

                return DeleteActorResult.Deleted;
            });

        async Task<ActorDTO?> IActorService.GetActorByIdAsync(int id)
        {
            var actor = await _unitOfWork.Actors.GetActorAsync(id);

            if (actor is null)
            {
                return null;
            }

            return DtoMapper.ToActorDTO(actor);
        }

        async Task<PagedResult<ActorDTO>> IActorService.GetActorsByBirthYearAsync(int birthYear, PagingParameters pagingParameters)
        {
            var actorsPage = await _unitOfWork.Actors.GetActorsByBirthYearAsync(birthYear, pagingParameters);
            var actorsDTOs = actorsPage.Items.Select(DtoMapper.ToActorDTO).ToList();

            return new PagedResult<ActorDTO>(actorsDTOs, actorsPage.TotalItems, actorsPage.CurrentPage, actorsPage.PageSize);
        }

        async Task<PagedResult<ActorDTO>> IActorService.GetActorsByMovieIdAsync(int movieId, PagingParameters pagingParameters)
        {
            var actorsPage = await _unitOfWork.Actors.GetActorsByMovieIdAsync(movieId, pagingParameters);
            var actorsDTOs = actorsPage.Items.Select(DtoMapper.ToActorDTO).ToList();

            return new PagedResult<ActorDTO>(actorsDTOs, actorsPage.TotalItems, actorsPage.CurrentPage, actorsPage.PageSize);
        }

        async Task<PagedResult<ActorDTO>> IActorService.GetActorsByMovieTitleAsync(string title, PagingParameters pagingParameters)
        {
            var actorsPage = await _unitOfWork.Actors.GetActorsByMovieTitleAsync(title.Trim(), pagingParameters);
            var actorsDTOs = actorsPage.Items.Select(DtoMapper.ToActorDTO).ToList();

            return new PagedResult<ActorDTO>(actorsDTOs, actorsPage.TotalItems, actorsPage.CurrentPage, actorsPage.PageSize);
        }

        Task<ActorDTO?> IActorService.UpdateActorAsync(int id, ActorWriteDTO actorWriterDto)
            => _unitOfWork.ExecuteInTransactionAsync<ActorDTO?>(async () =>
            {
                var actor = await _unitOfWork.Actors.GetActorAsync(id);

                if (actor is null)
                {
                    return null;
                }

                actor.StageName = actorWriterDto.StageName;

                _personService.UpdatePersonInMemory(actor.Person, new PersonUpdateDTO
                {
                    Name = actorWriterDto.Name,
                    LastName = actorWriterDto.LastName,
                    BirthDate = actorWriterDto.BirthDate
                });

                await _unitOfWork.SaveChangesAsync();

                return DtoMapper.ToActorDTO(actor);
            });
    }
}
