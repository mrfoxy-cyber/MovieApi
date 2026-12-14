using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Services;
using Xunit;

namespace MovieAPI.Tests;

public class MovieBusinessRuleTests
{
    [Fact]
    public async Task DocumentarySavesTenthActorAndRejectsAnEleventh()
    {
        var actors = Enumerable.Range(1, 11)
            .Select(id => new ActorDTO { Id = id, Name = "Actor", LastName = id.ToString() })
            .ToList();
        var movie = new MovieDTO
        {
            Id = 7, Title = "Wild Rivers", Genre = "Documentary", GenreId = 2,
            Actors = actors.Take(9).ToList()
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetForCastAssignmentAsync), method);
                Assert.Equal(movie.Id, args![0]);
                return Task.FromResult<MovieDTO?>(movie);
            }),
            Actors = RepositoryStub.For<IActorRepository>((method, args) =>
            {
                if (method == nameof(IActorRepository.GetActorAsync))
                {
                    int actorId = Assert.IsType<int>(args![0]);
                    return Task.FromResult(actors.SingleOrDefault(actor => actor.Id == actorId));
                }

                Assert.Equal(nameof(IActorRepository.StageActorAssignmentToMovieAsync), method);
                var actor = actors.Single(actor => actor.Id == Assert.IsType<int>(args![0]));
                Assert.Equal(movie.Id, args![1]);
                movie.Actors.Add(actor);
                return Task.CompletedTask;
            })
        };
        IActorService service = ServiceManager.Create(work).Actors;

        var tenth = await service.AddActorToMovieAsync(movie.Id, 10);
        Assert.True(tenth.IsSuccess);
        Assert.Equal(actors.Take(10), movie.Actors);
        Assert.Equal(1, work.SaveCalls);

        var eleventh = await service.AddActorToMovieAsync(movie.Id, 11);
        Assert.Equal(ServiceError.Conflict, eleventh.Error);
        Assert.Equal(actors.Take(10), movie.Actors);
        Assert.DoesNotContain(actors[10], movie.Actors);
        Assert.Equal(1, work.SaveCalls);
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(10, false)]
    public async Task ReviewLimitAllowsTenthAndRejectsEleventh(int existingCount, bool accepted)
    {
        const int movieId = 7;
        var reviewer = new Person { Id = 3, Name = "Alex", LastName = "Rivera" };
        var reviews = Enumerable.Range(1, existingCount)
            .Select(id => new ReviewDTO { Id = id, ReviewerName = "Existing reviewer" })
            .ToList();
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                Assert.Equal(nameof(IMovieRepository.AnyAsync), method);
                Assert.Equal(movieId, args![0]);
                return Task.FromResult(true);
            }),
            Persons = RepositoryStub.For<IPersonRepository>((method, args) =>
            {
                Assert.Equal(nameof(IPersonRepository.GetPersonAsync), method);
                Assert.Equal(reviewer.Id, args![0]);
                return Task.FromResult<PersonDTO?>(new PersonDTO
                    { Id = reviewer.Id, Name = reviewer.Name, LastName = reviewer.LastName });
            }),
            Reviews = RepositoryStub.For<IReviewRepository>((method, args) =>
            {
                if (method == nameof(IReviewRepository.GetReviewsAsync))
                {
                    Assert.Equal(movieId, args![1]);
                    return Task.FromResult(new PagedResult<ReviewDTO>(reviews, reviews.Count, 1, 10));
                }

                Assert.Equal(nameof(IReviewRepository.StageInsertAsync), method);
                Assert.Equal(movieId, args![0]);
                var request = Assert.IsType<ReviewCreateDTO>(args[1]);
                Assert.Equal(reviewer.Id, request.ReviewerId);
                var review = new ReviewDTO
                {
                    ReviewerName = reviewer.Name + " " + reviewer.LastName,
                    Comment = request.Comment, Rating = request.Rating
                };
                reviews.Add(review);
                return Task.FromResult<Func<ReviewDTO>>(() => review);
            })
        };

        work.PendingChanges = accepted;
        var result = await ServiceManager.Create(work).Reviews.CreateReviewAsync(movieId,
            new ReviewCreateDTO { ReviewerId = reviewer.Id, Rating = 5, Comment = "New review" });

        Assert.Equal(10, reviews.Count);
        Assert.Equal(accepted, result.IsSuccess);
        if (accepted)
        {
            Assert.Equal(1, work.SaveCalls);
            Assert.Equal("New review", result.Value!.Comment);
            Assert.Equal("Alex Rivera", result.Value.ReviewerName);
        }
        else
        {
            Assert.Equal(ServiceError.Conflict, result.Error);
            Assert.Equal(0, work.SaveCalls);
        }
    }

    [Fact]
    public async Task CreateRejectsTitleOwnedByAnotherMovie()
    {
        var owner = new MovieMetadata { Id = 2, Title = "Taken" };
        var work = WithExistingTitle(owner);

        var result = await ServiceManager.Create(work).Movies.CreateMovieAsync(
            new MovieCreateDTO { Title = $" {owner.Title} ", GenreId = 1, Year = 2024, Duration = 6000 });

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal("Title", result.Field);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    public async Task RenameRejectsTitleOwnedByAnotherMovie(string operation)
    {
        var owner = new MovieMetadata { Id = 2, Title = "Taken" };
        var movie = new MovieDTO { Id = 7, Title = "Original", GenreId = 1, Year = 2020, Duration = 6000 };
        var work = WithExistingTitle(owner, movie);
        var service = ServiceManager.Create(work).Movies;

        ServiceResult<MovieDTO> result;
        if (operation == "PUT")
        {
            result = await service.UpdateMovieAsync(movie.Id, new MovieUpdateDTO
            {
                Title = $" {owner.Title} ", GenreId = movie.GenreId, Year = 2024, Duration = movie.Duration
            });
        }
        else
        {
            var patch = new JsonPatchDocument<MovieDTO>();
            patch.Replace(dto => dto.Year, 2024);
            patch.Replace(dto => dto.Title, $" {owner.Title} ");
            result = await service.PatchMovieAsync(movie.Id, patch);
        }

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal("Title", result.Field);
        Assert.Equal(("Original", 2020), (movie.Title, movie.Year));
        Assert.Equal(0, work.SaveCalls);
    }

    private static TestUnitOfWork WithExistingTitle(MovieMetadata owner, MovieDTO? movieToUpdate = null) => new()
    {
        Genres = RepositoryStub.For<IGenreRepository>((method, _) =>
        {
            Assert.Equal(nameof(IGenreRepository.GetGenreAsync), method);
            return Task.FromResult<GenreDTO?>(new GenreDTO { Id = 1, Name = "Drama" });
        }),
        Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
        {
            if (method == nameof(IMovieRepository.GetDetailsAsync))
            {
                Assert.NotNull(movieToUpdate);
                Assert.Equal(movieToUpdate.Id, args![0]);
                return Task.FromResult<MovieDTO?>(movieToUpdate);
            }

            Assert.Equal(nameof(IMovieRepository.TitleExistsAsync), method);
            Assert.Equal(owner.Title, args![0]);
            Assert.Equal(movieToUpdate?.Id, args[1]);
            return Task.FromResult(owner.Id != movieToUpdate?.Id);
        })
    };
}
