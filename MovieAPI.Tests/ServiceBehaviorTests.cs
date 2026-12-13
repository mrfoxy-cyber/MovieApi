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
            work.PendingChanges = true;
            return null;
        });
        work.Save = () =>
        {
            Assert.True(work.InTransaction);
            Assert.True(staged);
            return Task.FromResult(1);
        };

        var deleted = await ServiceManager.Create(work).Movies.DeleteMovieAsync(movie.Id);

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
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, _) => method switch
            {
                nameof(IMovieRepository.GetAsync) => Task.FromResult<Movie?>(movie),
                nameof(IMovieRepository.MarkMovieForDeletion) => null,
                _ => throw new InvalidOperationException(method)
            }),
            Save = () => Task.FromException<int>(failure)
        };

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ServiceManager.Create(work).Movies.DeleteMovieAsync(movie.Id));
        Assert.Same(failure, thrown);
        Assert.Equal(1, work.SaveCalls);
        Assert.False(work.InTransaction);
    }

    [Theory]
    [InlineData(99, "Drama", null, "GenreId")]
    [InlineData(null, "Missing", null, "Genre")]
    [InlineData(1, "Comedy", "Drama", "Genre")]
    public async Task CreatingMovieWithUnknownOrConflictingGenreDoesNotSave(
        int? genreId, string genreName, string? storedName, string expectedField)
    {
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((method, args) =>
            {
                if (genreId is int id)
                {
                    Assert.Equal(nameof(IGenreRepository.GetGenreAsync), method);
                    Assert.Equal(id, args![0]);
                }
                else
                {
                    Assert.Equal(nameof(IGenreRepository.GetGenreByNameAsync), method);
                    Assert.Equal(genreName, args![0]);
                }
                return Task.FromResult(storedName is null ? null : new Genre { Id = 1, Name = storedName });
            })
        };

        var result = await ServiceManager.Create(work).Movies.CreateMovieAsync(
            new MovieCreateV2DTO { Title = "Example", Year = 2020, GenreId = genreId, Genre = genreName, Duration = 120 });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(expectedField, result.Field);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task InvalidGenreDoesNotPartiallyUpdateMovie()
    {
        var movie = new Movie { Id = 7, Title = "Original", Year = 2020, GenreId = 1, Duration = 120 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult<Movie?>(movie)),
            Genres = RepositoryStub.For<IGenreRepository>((method, args) =>
            {
                Assert.Equal(nameof(IGenreRepository.GetGenreAsync), method);
                Assert.Equal(99, args![0]);
                return Task.FromResult<Genre?>(null);
            })
        };

        var result = await ServiceManager.Create(work).Movies.UpdateMovieAsync(7,
            new MovieUpdateDTO { Title = "Changed", Year = 2021, GenreId = 99, Duration = 150 });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("Original", movie.Title);
        Assert.Equal(1, movie.GenreId);
        Assert.Equal(120, movie.Duration);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovieCreationWaitsForSaveAndReturnsGeneratedId(bool useGenreName)
    {
        Movie? staged = null;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Genres = RepositoryStub.For<IGenreRepository>((method, args) =>
            {
                if (useGenreName)
                {
                    Assert.Equal(nameof(IGenreRepository.GetGenreByNameAsync), method);
                    Assert.Equal("Drama", args![0]);
                }
                else
                {
                    Assert.Equal(nameof(IGenreRepository.GetGenreAsync), method);
                    Assert.Equal(1, args![0]);
                }
                return Task.FromResult<Genre?>(new Genre { Id = 1, Name = "Drama" });
            }),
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

        var operation = ServiceManager.Create(work).Movies.CreateMovieAsync(
            new MovieCreateV2DTO
            {
                Title = "Example", Year = 2020, Duration = 120,
                Genre = useGenreName ? "Drama" : null, GenreId = useGenreName ? null : 1
            });

        Assert.False(operation.IsCompleted);
        Assert.Equal(1, work.SaveCalls);
        gate.SetResult();
        var result = await operation;
        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value!.Id);
        Assert.Equal(1, staged!.GenreId);
        Assert.Equal("Drama", result.Value.Genre);
        Assert.Equal(1, work.SaveCalls);
    }

    [Theory]
    [InlineData("POST", 3001)]
    [InlineData("PUT", 10000)]
    public async Task MovieDraftValidatesYearForDirectServiceCalls(string method, int invalidYear)
    {
        var movie = new Movie { Id = 7, Title = "Original", Year = 2020 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetForUpdateAsync), name);
                return Task.FromResult<Movie?>(movie);
            })
        };
        var service = ServiceManager.Create(work).Movies;
        var result = method == "POST"
            ? await service.CreateMovieAsync(new MovieCreateV2DTO { Title = "New", GenreId = 1, Duration = 120, Year = invalidYear })
            : await service.UpdateMovieAsync(movie.Id, new MovieUpdateDTO { Title = "Edited", GenreId = 1, Duration = 120, Year = invalidYear });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("Year", result.Field);
        Assert.Equal(("Original", 2020), (movie.Title, movie.Year));
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task SaveFailureDoesNotReturnMovieCreationSuccess()
    {
        var failure = new InvalidOperationException("Save failed");
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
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
            ServiceManager.Create(work).Movies.CreateMovieAsync(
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

        var result = await ServiceManager.Create(work).Reviews.GetReviewsByMovieIdAsync(7, new PagingParameters());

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

        var result = await ServiceManager.Create(work).Reviews.CreateReviewAsync(7,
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

        var result = await ServiceManager.Create(work).Genres.DeleteGenreAsync(1);

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedActorAssignmentNeverSavesTwice(bool allowExistingAssignment)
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
        IActorService service = ServiceManager.Create(work).Actors;

        var result = await service.AddActorToMovieAsync(7, 3, allowExistingAssignment);

        Assert.Equal(allowExistingAssignment, result.IsSuccess);
        if (!allowExistingAssignment) Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Single(actor.Movies);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task GenreCreationReturnsGeneratedIdAfterOneSave()
    {
        var work = new TestUnitOfWork();
        Genre? staged = null;
        work.Genres = RepositoryStub.For<IGenreRepository>((method, args) =>
        {
            Assert.Equal(nameof(IGenreRepository.StageGenreAddition), method);
            staged = Assert.IsType<Genre>(args![0]);
            work.PendingChanges = true;
            return null;
        });
        work.Save = () =>
        {
            Assert.True(work.InTransaction);
            staged!.Id = 12;
            return Task.FromResult(1);
        };

        var result = await ServiceManager.Create(work).Genres.CreateGenreAsync(new GenreWriteDTO { Name = "Drama" });

        Assert.True(result.IsSuccess);
        Assert.Equal(12, result.Value!.Id);
        Assert.Equal(1, work.SaveCalls);
    }

    [Fact]
    public async Task ActorCreationRejectsIncompleteSaveBeforeVerification()
    {
        var work = new TestUnitOfWork();
        work.Actors = RepositoryStub.For<IActorRepository>((method, _) =>
        {
            Assert.Equal(nameof(IActorRepository.StageActorAddition), method);
            work.PendingChanges = true;
            return null;
        });
        work.Save = () => Task.FromResult(1);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceManager.Create(work).Actors.CreateActorAsync(new ActorWriteDTO { Name = "Alex", LastName = "Rivera" }));

        Assert.Contains("Expected 2 saved entries", failure.Message);
        Assert.Equal(1, work.SaveCalls);
    }

    [Fact]
    public async Task ActorCreationSavesOnceBeforeVerifyingGeneratedIds()
    {
        var work = new TestUnitOfWork();
        Actor? staged = null;
        bool verified = false;
        work.Actors = RepositoryStub.For<IActorRepository>((method, args) =>
        {
            Assert.True(work.InTransaction);
            if (method == nameof(IActorRepository.StageActorAddition))
            {
                staged = Assert.IsType<Actor>(args![0]);
                work.PendingChanges = true;
                return null;
            }
            Assert.Equal(nameof(IActorRepository.GetActorForVerificationAsync), method);
            Assert.Equal(42, args![0]);
            verified = true;
            return Task.FromResult(staged);
        });
        work.Save = () =>
        {
            Assert.True(work.InTransaction);
            Assert.NotNull(staged);
            staged.Id = 42;
            staged.Person.Id = 8;
            return Task.FromResult(2);
        };

        var result = await ServiceManager.Create(work).Actors.CreateActorAsync(
            new ActorWriteDTO { Name = "Alex", LastName = "Rivera" });

        Assert.True(verified);
        Assert.Equal(42, result.Value!.Id);
        Assert.Equal(1, work.SaveCalls);
    }

    [Theory]
    [InlineData(DeleteActorResult.Deleted)]
    [InlineData(DeleteActorResult.NotFound)]
    [InlineData(DeleteActorResult.HasMovies)]
    public async Task ActorDeletionSavesOnlyForDeletedOutcome(DeleteActorResult expected)
    {
        var actor = new Actor { Id = 3, Person = new Person { Name = "Alex", LastName = "Rivera" } };
        if (expected == DeleteActorResult.HasMovies)
            actor.Movies.Add(new Movie { Id = 7, Title = "Example" });

        var work = new TestUnitOfWork();
        bool staged = false;
        work.Actors = RepositoryStub.For<IActorRepository>((method, args) =>
        {
            Assert.True(work.InTransaction);
            if (method == nameof(IActorRepository.GetActorWithMoviesAsync))
                return Task.FromResult(expected == DeleteActorResult.NotFound ? null : actor);
            Assert.Equal(nameof(IActorRepository.MarkActorForDeletion), method);
            Assert.Same(actor, args![0]);
            staged = true;
            work.PendingChanges = true;
            return null;
        });

        var result = await ServiceManager.Create(work).Actors.DeleteActorAsync(actor.Id);
        Assert.Equal(expected, result);
        Assert.Equal(expected == DeleteActorResult.Deleted, staged);
        Assert.Equal(staged ? 1 : 0, work.SaveCalls);
    }

    [Fact]
    public async Task PersonReadSkipsTransactionAndMissingPersonUpdateSkipsSave()
    {
        var work = new TestUnitOfWork();
        var observedTransactions = new List<bool>();
        work.Persons = RepositoryStub.For<IPersonRepository>((method, _) =>
        {
            Assert.Equal(nameof(IPersonRepository.GetPersonAsync), method);
            observedTransactions.Add(work.InTransaction);
            return Task.FromResult<Person?>(null);
        });

        var persons = ServiceManager.Create(work).Persons;
        Assert.Null(await persons.GetPersonByIdAsync(7));
        Assert.Null(await persons.UpdatePersonAsync(7, new PersonUpdateDTO { Name = "Alex", LastName = "Rivera" }));
        Assert.Equal(new[] { false, true }, observedTransactions);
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
            PendingChanges = true,
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<Person?>(person))
        };

        var result = await ServiceManager.Create(work).Persons.UpdatePersonAsync(10, new PersonUpdateDTO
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
