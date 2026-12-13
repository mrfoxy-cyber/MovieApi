using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Services;
using Xunit;

namespace MovieAPI.Tests;

public class ServiceBehaviorTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovieDeletionSavesOnlyWhenFound(bool exists)
    {
        var movie = new Movie { Id = 7, Title = "Example" };
        var work = new TestUnitOfWork();
        bool staged = false;
        work.Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
        {
            Assert.True(work.InTransaction);
            if (method == nameof(IMovieRepository.GetAsync))
            {
                Assert.Equal(movie.Id, args![0]);
                return Task.FromResult<Movie?>(exists ? movie : null);
            }

            Assert.Equal(nameof(IMovieRepository.MarkMovieForDeletion), method);
            Assert.Same(movie, args![0]);
            staged = true;
            return null;
        });
        work.Save = () =>
        {
            Assert.True(work.InTransaction);
            Assert.True(staged);
            return Task.FromResult(1);
        };

        var deleted = await MovieServiceInterceptor.Create(work).DeleteMovieAsync(movie.Id);

        Assert.Equal(exists, deleted);
        Assert.Equal(exists, staged);
        Assert.Equal(exists ? 1 : 0, work.SaveCalls);
        Assert.False(work.InTransaction);
    }

    [Fact]
    public async Task MovieDeletionPropagatesSaveFailure()
    {
        var movie = new Movie { Id = 7, Title = "Example" };
        var failure = new InvalidOperationException("Save failed");
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((method, _) => method switch
            {
                nameof(IMovieRepository.GetAsync) => Task.FromResult<Movie?>(movie),
                nameof(IMovieRepository.MarkMovieForDeletion) => null,
                _ => throw new InvalidOperationException(method)
            }),
            Save = () => Task.FromException<int>(failure)
        };

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => MovieServiceInterceptor.Create(work).DeleteMovieAsync(movie.Id));
        Assert.Same(failure, thrown);
        Assert.Equal(1, work.SaveCalls);
        Assert.False(work.InTransaction);
    }

    [Fact]
    public async Task CreatingMovieWithMissingGenreDoesNotSave()
    {
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult<Genre?>(null))
        };

        var result = await MovieServiceInterceptor.Create(work).CreateMovieAsync(
            new MovieCreateV2DTO { Title = "Example", Year = 2020, GenreId = 99, Duration = 120 });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("GenreId", result.Field);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task InvalidGenreDoesNotPartiallyUpdateMovie()
    {
        var movie = new Movie { Id = 7, Title = "Original", Year = 2020, GenreId = 1, Duration = 120 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult<Movie?>(movie)),
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => Task.FromResult<Genre?>(null))
        };

        var result = await MovieServiceInterceptor.Create(work).UpdateMovieAsync(7,
            new MovieUpdateDTO { Title = "Changed", Year = 2021, GenreId = 99, Duration = 150 });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("Original", movie.Title);
        Assert.Equal(1, movie.GenreId);
        Assert.Equal(120, movie.Duration);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task MovieCreationWaitsForSaveAndReturnsGeneratedId()
    {
        Movie? staged = null;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                Task.FromResult<Genre?>(new Genre { Id = 1, Name = "Drama" })),
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                if (name == nameof(IMovieRepository.GetFilteredAsync))
                    return Task.FromResult(new PagedResult<Movie>([], 0, 1, 2));
                Assert.Equal(nameof(IMovieRepository.StageMovieAddition), name);
                staged = (Movie)args![0]!;
                return null;
            })
        };
        work.Save = async () =>
        {
            await gate.Task;
            staged!.Id = 42;
            return 1;
        };

        var operation = MovieServiceInterceptor.Create(work).CreateMovieAsync(
            new MovieCreateV2DTO { Title = "Example", Year = 2020, GenreId = 1, Duration = 120 });

        Assert.False(operation.IsCompleted);
        Assert.Equal(1, work.SaveCalls);
        gate.SetResult();
        var result = await operation;
        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value!.Id);
    }

    [Fact]
    public async Task SaveFailureDoesNotReturnMovieCreationSuccess()
    {
        var failure = new InvalidOperationException("Save failed");
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                Task.FromResult<Genre?>(new Genre { Id = 1, Name = "Drama" })),
            Movies = RepositoryStub.For<IMovieRepository>((name, _) => name switch
            {
                nameof(IMovieRepository.GetFilteredAsync) => Task.FromResult(new PagedResult<Movie>([], 0, 1, 2)),
                nameof(IMovieRepository.StageMovieAddition) => null,
                _ => throw new InvalidOperationException(name)
            }),
            Save = () => Task.FromException<int>(failure)
        };

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            MovieServiceInterceptor.Create(work).CreateMovieAsync(
                new MovieCreateV2DTO { Title = "Example", GenreId = 1, Year = 2020, Duration = 120 }));

        Assert.Same(failure, thrown);
        Assert.Equal(1, work.SaveCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EmptyReviewsAreDifferentFromMissingMovie(bool movieExists)
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(movieExists)),
            Reviews = RepositoryStub.For<IReviewRepository>((_, _) =>
                Task.FromResult(new PagedResult<Review>([], 0, 1, 10)))
        };

        var result = await new ReviewService(work).GetReviewsByMovieIdAsync(7, new PagingParameters());

        if (movieExists) Assert.Empty(result.Value!.Items);
        else Assert.Equal(ServiceError.NotFound, result.Error);
        Assert.Equal(movieExists, result.IsSuccess);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task MissingReviewerPreventsReviewCreation()
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(true)),
            Reviews = RepositoryStub.For<IReviewRepository>((_, _) => Task.FromResult(new PagedResult<Review>([], 0, 1, 10))),
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<Person?>(null))
        };

        var result = await new ReviewService(work).CreateReviewAsync(7,
            new ReviewCreateDTO { ReviewerId = 99, Rating = 4 });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("ReviewerId", result.Field);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task GenreInUseCannotBeDeleted()
    {
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((name, _) =>
            {
                Assert.Equal(nameof(IGenreRepository.GetGenreAsync), name);
                return Task.FromResult<Genre?>(new Genre { Id = 1, Name = "Drama" });
            }),
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(true))
        };

        var result = await new GenreService(work).DeleteGenreAsync(1);

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task ActorCannotBeAssignedTwiceToSameMovie()
    {
        var movie = new Movie { Id = 7, Title = "Example" };
        var actor = new Actor
        {
            Id = 3,
            Person = new Person { Name = "Alex", LastName = "Rivera" },
            Movies = [movie]
        };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult<Movie?>(movie)),
            Actors = RepositoryStub.For<IActorRepository>((name, _) =>
            {
                Assert.Equal(nameof(IActorRepository.GetActorWithMoviesAsync), name);
                return Task.FromResult<Actor?>(actor);
            })
        };
        IActorService service = new ActorService(work, new PersonService(work));

        var result = await service.AddActorToMovieAsync(7, 3);

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Single(actor.Movies);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task PersonUpdatePreservesSharedIdentityAndIndependentStageNames()
    {
        var person = new Person { Id = 10, Name = "Alex", LastName = "Rivera" };
        var actor = new Actor { Id = 3, Person = person, StageName = "Alex Rivers" };
        var otherActor = new Actor { Id = 4, Person = person, StageName = "Other identity" };
        var work = new TestUnitOfWork
        {
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<Person?>(person))
        };

        var result = await new PersonService(work).UpdatePersonAsync(10, new PersonUpdateDTO
        {
            Name = "Alexandra", LastName = "Rivera", BirthDate = new DateTime(1990, 5, 12)
        });

        Assert.Same(person, actor.Person);
        Assert.Same(person, otherActor.Person);
        Assert.Equal("Alexandra", otherActor.Person.Name);
        Assert.Equal("Alex Rivers", actor.StageName);
        Assert.Equal("Other identity", otherActor.StageName);
        Assert.Equal(new DateTime(1990, 5, 12), result!.BirthDate);
        Assert.Equal(1, work.SaveCalls);
    }
}
