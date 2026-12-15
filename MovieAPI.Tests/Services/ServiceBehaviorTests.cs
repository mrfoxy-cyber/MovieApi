using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Services;

public class ServiceBehaviorTests
{
    [Theory]
    [Trait("Priority", "Critical")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PatchCannotBypassDetailValidationByClearingEveryField(bool hasDetails)
    {
        var movie = new MovieDTO
        {
            Id = 7, Title = "Original", Year = 2024, Duration = 120, GenreId = 1, Genre = "Drama",
            Synopsis = hasDetails ? "Original synopsis" : null,
            LanguageId = hasDetails ? 2 : null,
            CurrencyId = hasDetails ? 3 : null,
            BudgetAmount = hasDetails ? 100m : null
        };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((method, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetDetailsAsync), method);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        var patch = new Microsoft.AspNetCore.JsonPatch.SystemTextJson.JsonPatchDocument<MovieDTO>();
        patch.Replace(dto => dto.Year, 2025);
        patch.Replace(dto => dto.Synopsis, null);
        patch.Replace(dto => dto.LanguageId, null);
        patch.Replace(dto => dto.CurrencyId, null);
        patch.Replace(dto => dto.BudgetAmount, null);

        var result = await ServiceManager.Create(work).Movies.PatchMovieAsync(movie.Id, patch);

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("LanguageId", result.Field);
        Assert.Equal(2024, movie.Year);
        Assert.Equal(hasDetails ? "Original synopsis" : null, movie.Synopsis);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "Critical")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovieDeletionSavesOnlyWhenFound(bool exists)
    {
        var movie = new MovieDTO { Id = 7, Title = "Example" };
        var work = new TestUnitOfWork();
        bool staged = false;
        work.Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
        {
            Assert.True(work.InTransaction);
            Assert.Equal(nameof(IMovieRepository.StageDeleteAsync), method);
            Assert.Equal(movie.Id, args![0]);
            staged = exists;
            work.PendingChanges = exists;
            return Task.FromResult(exists);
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
    [Trait("Priority", "Critical")]
    public async Task MovieDeletionPropagatesSaveFailure()
    {
        var movie = new MovieDTO { Id = 7, Title = "Example" };
        var failure = new InvalidOperationException("Save failed");
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, _) => method switch
            {
                nameof(IMovieRepository.StageDeleteAsync) => Task.FromResult(true),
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
    [Trait("Priority", "Normal")]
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
                return Task.FromResult(storedName is null ? null : new GenreDTO { Id = 1, Name = storedName });
            })
        };

        var result = await ServiceManager.Create(work).Movies.CreateMovieAsync(
            new MovieCreateDTO { Title = "Example", Year = 2020, GenreId = genreId, Genre = genreName, Duration = 120 });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(expectedField, result.Field);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "Critical")]
    public async Task InvalidGenreDoesNotPartiallyUpdateMovie()
    {
        var movie = new MovieDTO { Id = 7, Title = "Original", Year = 2020, GenreId = 1, Duration = 120 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult<MovieDTO?>(movie)),
            Genres = RepositoryStub.For<IGenreRepository>((method, args) =>
            {
                Assert.Equal(nameof(IGenreRepository.GetGenreAsync), method);
                Assert.Equal(99, args![0]);
                return Task.FromResult<GenreDTO?>(null);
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
    [Trait("Priority", "Critical")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovieCreationWaitsForSaveAndReturnsGeneratedId(bool useGenreName)
    {
        MovieDTO? staged = null;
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
                return Task.FromResult<GenreDTO?>(new GenreDTO { Id = 1, Name = "Drama" });
            }),
            Movies = RepositoryStub.For<IMovieRepository>((name, args) =>
            {
                if (name == nameof(IMovieRepository.TitleExistsAsync))
                    return Task.FromResult(false);
                Assert.Equal(nameof(IMovieRepository.StageInsertAsync), name);
                staged = (MovieDTO)args![0]!;
                return Task.FromResult<Func<MovieDTO>>(() => staged!);
            })
        };
        work.Save = async () =>
        {
            await gate.Task;
            staged!.Id = 42;
            return 1;
        };

        var operation = ServiceManager.Create(work).Movies.CreateMovieAsync(
            new MovieCreateDTO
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
    [Trait("Priority", "Normal")]
    [InlineData("POST", 3001)]
    [InlineData("PUT", 10000)]
    public async Task MovieValidationRejectsInvalidYearForDirectServiceCalls(string method, int invalidYear)
    {
        var movie = new MovieDTO { Id = 7, Title = "Original", Year = 2020 };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((name, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetDetailsAsync), name);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        var service = ServiceManager.Create(work).Movies;
        var result = method == "POST"
            ? await service.CreateMovieAsync(new MovieCreateDTO { Title = "New", GenreId = 1, Duration = 120, Year = invalidYear })
            : await service.UpdateMovieAsync(movie.Id, new MovieUpdateDTO { Title = "Edited", GenreId = 1, Duration = 120, Year = invalidYear });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("Year", result.Field);
        Assert.Equal(("Original", 2020), (movie.Title, movie.Year));
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "Critical")]
    public async Task SaveFailureDoesNotReturnMovieCreationSuccess()
    {
        var failure = new InvalidOperationException("Save failed");
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                Task.FromResult<GenreDTO?>(new GenreDTO { Id = 1, Name = "Drama" })),
            Movies = RepositoryStub.For<IMovieRepository>((name, _) => name switch
            {
                nameof(IMovieRepository.TitleExistsAsync) => Task.FromResult(false),
                nameof(IMovieRepository.StageInsertAsync) => Task.FromResult<Func<MovieDTO>>(() => new MovieDTO { Title = "Example" }),
                _ => throw new InvalidOperationException(name)
            }),
            Save = () => Task.FromException<int>(failure)
        };

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceManager.Create(work).Movies.CreateMovieAsync(
                new MovieCreateDTO { Title = "Example", GenreId = 1, Year = 2020, Duration = 120 }));

        Assert.Same(failure, thrown);
        Assert.Equal(1, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "Normal")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EmptyReviewsAreDifferentFromMissingMovie(bool movieExists)
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(movieExists)),
            Reviews = RepositoryStub.For<IReviewRepository>((_, _) =>
                Task.FromResult(new PagedResult<ReviewDTO>([], 0, 1, 10)))
        };

        var result = await ServiceManager.Create(work).Reviews.GetReviewsByMovieIdAsync(7, new PagingParameters());

        if (movieExists) Assert.Empty(result.Value!.Items);
        else Assert.Equal(ServiceError.NotFound, result.Error);
        Assert.Equal(movieExists, result.IsSuccess);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "Normal")]
    public async Task MissingReviewerPreventsReviewCreation()
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(true)),
            Reviews = RepositoryStub.For<IReviewRepository>((_, _) => Task.FromResult(new PagedResult<ReviewDTO>([], 0, 1, 10))),
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<PersonDTO?>(null))
        };

        var result = await ServiceManager.Create(work).Reviews.CreateReviewAsync(7,
            new ReviewCreateDTO { ReviewerId = 99, Rating = 4 });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("ReviewerId", result.Field);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "Critical")]
    [Trait("TestType", "Service unit")]
    [Trait("BusinessRule", "BR-010")]
    [Trait("TestCase", "BR-010-T01")]
    public async Task GenreInUseCannotBeDeleted()
    {
        var work = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((name, _) =>
            {
                Assert.Equal(nameof(IGenreRepository.GetGenreAsync), name);
                return Task.FromResult<GenreDTO?>(new GenreDTO { Id = 1, Name = "Drama" });
            }),
            Movies = RepositoryStub.For<IMovieRepository>((_, _) => Task.FromResult(true))
        };

        var result = await ServiceManager.Create(work).Genres.DeleteGenreAsync(1);

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "Critical")]
    [Trait("TestType", "Service unit")]
    [Trait("BusinessRule", "BR-002")]
    [Trait("TestCase", "BR-002-T01")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedActorAssignmentNeverSavesTwice(bool allowExistingAssignment)
    {
        var movie = new MovieMetadata { Id = 7, Title = "Example" };
        var actor = new Actor
        {
            Id = 3,
            Person = new Person { Name = "Alex", LastName = "Rivera" },
            Movies = [movie]
        };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((_, _) =>
                Task.FromResult<MovieDTO?>(new MovieDTO
                {
                    Id = movie.Id, Title = movie.Title,
                    Actors = [new ActorDTO { Id = actor.Id, Name = "Alex", LastName = "Rivera" }]
                })),
            Actors = RepositoryStub.For<IActorRepository>((name, _) =>
            {
                Assert.Equal(nameof(IActorRepository.GetActorAsync), name);
                return Task.FromResult<ActorDTO?>(new ActorDTO { Id = actor.Id, Name = "Alex", LastName = "Rivera" });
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
    [Trait("Priority", "Critical")]
    public async Task GenreCreationReturnsGeneratedIdAfterOneSave()
    {
        var work = new TestUnitOfWork();
        GenreDTO? staged = null;
        work.Genres = RepositoryStub.For<IGenreRepository>((method, args) =>
        {
            Assert.Equal(nameof(IGenreRepository.StageInsert), method);
            var request = Assert.IsType<GenreWriteDTO>(args![0]);
            staged = new GenreDTO { Name = request.Name };
            work.PendingChanges = true;
            return (Func<GenreDTO>)(() => staged);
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
    [Trait("Priority", "Critical")]
    public async Task ActorCreationRejectsIncompleteSaveBeforeVerification()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<MovieAPI.Data.MovieContext>();
        Microsoft.EntityFrameworkCore.SqlServerDbContextOptionsExtensions.UseSqlServer(options,
            "Server=localhost;Database=NotOpened;Integrated Security=true;TrustServerCertificate=true");
        await using var context = new MovieAPI.Data.MovieContext(options.Options);
        var repository = new MovieAPI.Data.Repositories.ActorRepository(context);
        var work = new TestUnitOfWork();
        work.Actors = RepositoryStub.For<IActorRepository>((method, args) =>
        {
            Assert.Equal(nameof(IActorRepository.StageInsert), method);
            work.PendingChanges = true;
            return repository.StageInsert(Assert.IsType<ActorDTO>(args![0]));
        });
        work.Save = () => Task.FromResult(1);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceManager.Create(work).Actors.CreateActorAsync(new ActorDTO { Name = "Alex", LastName = "Rivera" }));

        Assert.Contains("Expected 2 saved entries", failure.Message);
        Assert.Equal(1, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "Critical")]
    public async Task ActorCreationSavesOnceBeforeVerifyingGeneratedIds()
    {
        var work = new TestUnitOfWork();
        ActorDTO? staged = null;
        bool verified = false;
        work.Actors = RepositoryStub.For<IActorRepository>((method, args) =>
        {
            Assert.True(work.InTransaction);
            Assert.Equal(nameof(IActorRepository.StageInsert), method);
            staged = Assert.IsType<ActorDTO>(args![0]);
            work.PendingChanges = true;
            return (Func<int, Task<ActorDTO>>)(savedEntries =>
            {
                Assert.True(work.InTransaction);
                Assert.Equal(2, savedEntries);
                Assert.Equal(42, staged.Id);
                verified = true;
                return Task.FromResult(staged);
            });
        });
        work.Save = () =>
        {
            Assert.True(work.InTransaction);
            Assert.NotNull(staged);
            staged.Id = 42;
            return Task.FromResult(2);
        };

        var result = await ServiceManager.Create(work).Actors.CreateActorAsync(
            new ActorDTO { Name = "Alex", LastName = "Rivera" });

        Assert.True(verified);
        Assert.Equal(42, result.Value!.Id);
        Assert.Equal(1, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "Critical")]
    [Trait("TestType", "Service unit")]
    [Trait("BusinessRule", "BR-009")]
    [Trait("TestCase", "BR-009-T01")]
    [InlineData(DeleteActorResult.Deleted)]
    [InlineData(DeleteActorResult.NotFound)]
    [InlineData(DeleteActorResult.HasMovies)]
    public async Task ActorDeletionSavesOnlyForDeletedOutcome(DeleteActorResult expected)
    {
        var actor = new Actor { Id = 3, Person = new Person { Name = "Alex", LastName = "Rivera" } };
        if (expected == DeleteActorResult.HasMovies)
            actor.Movies.Add(new MovieMetadata { Id = 7, Title = "Example" });

        var work = new TestUnitOfWork();
        bool staged = false;
        work.Actors = RepositoryStub.For<IActorRepository>((method, args) =>
        {
            Assert.True(work.InTransaction);
            if (method == nameof(IActorRepository.GetActorAsync))
                return Task.FromResult<ActorDTO?>(expected == DeleteActorResult.NotFound
                    ? null : new ActorDTO { Id = actor.Id, Name = "Alex", LastName = "Rivera" });
            if (method == nameof(IActorRepository.HasMoviesAsync))
                return Task.FromResult(expected == DeleteActorResult.HasMovies);
            Assert.Equal(nameof(IActorRepository.StageDeleteAsync), method);
            Assert.Equal(actor.Id, args![0]);
            staged = true;
            work.PendingChanges = true;
            return Task.CompletedTask;
        });

        var result = await ServiceManager.Create(work).Actors.DeleteActorAsync(actor.Id);
        Assert.Equal(expected, result);
        Assert.Equal(expected == DeleteActorResult.Deleted, staged);
        Assert.Equal(staged ? 1 : 0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "Critical")]
    public async Task PersonReadSkipsTransactionAndMissingPersonUpdateSkipsSave()
    {
        var work = new TestUnitOfWork();
        var observedTransactions = new List<bool>();
        work.Persons = RepositoryStub.For<IPersonRepository>((method, _) =>
        {
            Assert.Contains(method, new[] { nameof(IPersonRepository.GetPersonAsync), nameof(IPersonRepository.StageUpdateAsync) });
            observedTransactions.Add(work.InTransaction);
            return Task.FromResult<PersonDTO?>(null);
        });

        var persons = ServiceManager.Create(work).Persons;
        Assert.Null(await persons.GetPersonByIdAsync(7));
        Assert.Null(await persons.UpdatePersonAsync(7, new PersonDTO { Name = "Alex", LastName = "Rivera" }));
        Assert.Equal(new[] { false, true }, observedTransactions);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    [Trait("Priority", "Critical")]
    public async Task PersonUpdatePreservesSharedIdentityAndIndependentStageNames()
    {
        var person = new Person { Id = 10, Name = "Alex", LastName = "Rivera" };
        var actor = new Actor { Id = 3, Person = person, StageName = "Alex Rivers" };
        var otherActor = new Actor { Id = 4, Person = person, StageName = "Other identity" };
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<MovieAPI.Data.MovieContext>();
        Microsoft.EntityFrameworkCore.SqlServerDbContextOptionsExtensions.UseSqlServer(options,
            "Server=localhost;Database=NotOpened;Integrated Security=true;TrustServerCertificate=true");
        await using var context = new MovieAPI.Data.MovieContext(options.Options);
        context.AttachRange(actor, otherActor);
        var repository = new MovieAPI.Data.Repositories.PersonRepository(context);

        var result = await repository.StageUpdateAsync(10, new PersonDTO
        {
            Id = 999, Name = "Alexandra", LastName = "Rivera", BirthDate = new DateTime(1990, 5, 12)
        });

        Assert.Same(person, actor.Person);
        Assert.Same(person, otherActor.Person);
        Assert.Equal("Alexandra", otherActor.Person.Name);
        Assert.Equal("Alex Rivers", actor.StageName);
        Assert.Equal("Other identity", otherActor.StageName);
        Assert.Equal(new DateTime(1990, 5, 12), result!.BirthDate);
        Assert.Equal(10, result.Id);
        Assert.Equal(Microsoft.EntityFrameworkCore.EntityState.Modified, context.Entry(person).State);
    }
}
