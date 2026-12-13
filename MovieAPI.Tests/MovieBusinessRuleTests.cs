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
            .Select(id => new Actor { Id = id, Person = new Person { Name = "Actor", LastName = id.ToString() } })
            .ToList();
        var movie = new Movie
        {
            Id = 7, Title = "Wild Rivers", Genre = new Genre { Id = 2, Name = "Documentary" }, GenreId = 2,
            Actors = actors.Take(9).ToList()
        };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetForCastAssignmentAsync), method);
                Assert.Equal(movie.Id, args![0]);
                return Task.FromResult<Movie?>(movie);
            }),
            Actors = RepositoryStub.For<IActorRepository>((method, args) =>
            {
                if (method == nameof(IActorRepository.GetActorWithMoviesAsync))
                {
                    int actorId = Assert.IsType<int>(args![0]);
                    return Task.FromResult(actors.SingleOrDefault(actor => actor.Id == actorId));
                }

                Assert.Equal(nameof(IActorRepository.StageActorAssignmentToMovie), method);
                var actor = Assert.IsType<Actor>(args![0]);
                Assert.Same(movie, args[1]);
                movie.Actors.Add(actor);
                actor.Movies.Add(movie);
                return null;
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
        Assert.Empty(actors[10].Movies);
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
            .Select(id => new Review { Id = id, MovieId = movieId })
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
                return Task.FromResult<Person?>(reviewer);
            }),
            Reviews = RepositoryStub.For<IReviewRepository>((method, args) =>
            {
                if (method == nameof(IReviewRepository.GetReviewsAsync))
                {
                    Assert.Equal(movieId, args![1]);
                    return Task.FromResult(new PagedResult<Review>(reviews, reviews.Count, 1, 10));
                }

                Assert.Equal(nameof(IReviewRepository.StageReviewAddition), method);
                reviews.Add(Assert.IsType<Review>(args![0]));
                return null;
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
            Assert.Equal(movieId, reviews[^1].MovieId);
            Assert.Same(reviewer, reviews[^1].Reviewer);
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
        var owner = new Movie { Id = 2, Title = "Taken" };
        var work = WithExistingTitle(owner);

        var result = await ServiceManager.Create(work).Movies.CreateMovieAsync(
            new MovieCreateV2DTO { Title = $" {owner.Title} ", GenreId = 1, Year = 2024, Duration = 6000 });

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal("Title", result.Field);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    public async Task RenameRejectsTitleOwnedByAnotherMovie(string operation)
    {
        var owner = new Movie { Id = 2, Title = "Taken" };
        var movie = new Movie { Id = 7, Title = "Original", GenreId = 1, Year = 2020, Duration = 6000 };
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
            var patch = new JsonPatchDocument<MoviePatchDTO>();
            patch.Replace(dto => dto.Movie.Year, 2024);
            patch.Replace(dto => dto.Movie.Title, $" {owner.Title} ");
            result = await service.PatchMovieAsync(movie.Id, patch);
        }

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal("Title", result.Field);
        Assert.Equal(("Original", 2020), (movie.Title, movie.Year));
        Assert.Equal(0, work.SaveCalls);
    }

    private static TestUnitOfWork WithExistingTitle(Movie owner, Movie? movieToUpdate = null) => new()
    {
        Genres = RepositoryStub.For<IGenreRepository>((method, _) =>
        {
            Assert.Equal(nameof(IGenreRepository.GetGenreAsync), method);
            return Task.FromResult<Genre?>(new Genre { Id = 1, Name = "Drama" });
        }),
        Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
        {
            if (method == nameof(IMovieRepository.GetForUpdateAsync))
            {
                Assert.NotNull(movieToUpdate);
                Assert.Equal(movieToUpdate.Id, args![0]);
                return Task.FromResult<Movie?>(movieToUpdate);
            }

            Assert.Equal(nameof(IMovieRepository.GetFilteredAsync), method);
            Assert.Equal(owner.Title, args![3]);
            return Task.FromResult(new PagedResult<Movie>([owner], 1, 1, 2));
        })
    };
}
