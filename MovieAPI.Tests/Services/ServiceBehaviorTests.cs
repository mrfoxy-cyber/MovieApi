using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Services;

public class ServiceBehaviorTests
{
    private sealed class FixedClock(int year) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    [Trait("Priority", "Critical")]
    public async Task ReviewNoticesUseTheConfiguredClockAtTheAgeBoundary()
    {
        var movie = new MovieDTO
        {
            Id = 7,
            Year = 2000,
            Reviews = Enumerable.Range(1, 6)
                .Select(id => new ReviewDTO { Id = id, ReviewerName = "Viewer" }).ToList()
        };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((method, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetDetailsAsync), method);
                return Task.FromResult<MovieDTO?>(movie.Copy());
            })
        };

        var atLimit = await ServiceManager.Create(work, new FixedClock(2020)).Movies.GetMovieByIdAsync(7);
        var older = await ServiceManager.Create(work, new FixedClock(2021)).Movies.GetMovieByIdAsync(7);

        Assert.Null(atLimit!.ReviewLimitNotice);
        Assert.Equal(MovieAPI.Core.Errors.ErrorMessages.ReviewLimitExceeded(6, 5), older!.ReviewLimitNotice);
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [Trait("Priority", "Critical")]
    [InlineData(null, "Comedy", true)]
    [InlineData(2, null, true)]
    [InlineData(2, "Comedy", true)]
    [InlineData(2, "Drama", false)]
    [InlineData(1, "Comedy", false)]
    public async Task PatchResolvesGenreAndChecksBothFieldsWhenSupplied(int? id, string? name, bool valid)
    {
        var current = new MovieDTO { Id = 7, Title = "Original", Year = 2024, Duration = 120, GenreId = 1, Genre = "Drama" };
        MovieDTO? staged = null;
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                if (method == nameof(IMovieRepository.LoadRelatedDataAsync)) return Task.CompletedTask;
                if (method == nameof(IMovieRepository.GetSummaryAsync)) return Task.FromResult<MovieDTO?>(current);
                Assert.Equal(nameof(IMovieRepository.StageUpdateAsync), method);
                staged = Assert.IsType<MovieDTO>(args![0]);
                return Task.CompletedTask;
            }),
            Genres = RepositoryStub.For<IGenreRepository>((method, args) =>
            {
                if (id.HasValue)
                {
                    Assert.Equal(nameof(IGenreRepository.GetGenreAsync), method);
                    Assert.Equal(id.Value, args![0]);
                }
                else
                {
                    Assert.Equal(nameof(IGenreRepository.GetGenreByNameAsync), method);
                    Assert.Equal(name, args![0]);
                }
                return Task.FromResult<GenreDTO?>(new GenreDTO { Id = id ?? 2, Name = id == 1 ? "Drama" : "Comedy" });
            })
        };
        var patch = new MoviePatch
        {
            GenreId = id.HasValue ? new(id) : null,
            Genre = name is not null ? new(name) : null
        };

        var result = await ServiceManager.Create(work).Movies.PatchMovieAsync(current.Id, patch);

        Assert.Equal((1, "Drama"), (current.GenreId, current.Genre));
        Assert.Equal(valid ? 1 : 0, work.SaveCalls);
        if (valid)
        {
            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal((2, "Comedy"), (staged!.GenreId, staged.Genre));
        }
        else
        {
            Assert.Equal(ServiceError.Validation, result.Error);
            Assert.Equal(nameof(MovieDTO.Genre), result.Field);
            Assert.Null(staged);
        }
    }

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
                Assert.Equal(nameof(IMovieRepository.GetSummaryAsync), method);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        var patch = new MoviePatch
        {
            Year = new(2025),
            Synopsis = new(null),
            LanguageId = new(null),
            CurrencyId = new(null),
            BudgetAmount = new(null)
        };

        var result = await ServiceManager.Create(work).Movies.PatchMovieAsync(movie.Id, patch);

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(hasDetails ? "LanguageId" : "Details", result.Field);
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

        Assert.Equal(exists, deleted.IsSuccess);
        if (exists) Assert.True(deleted.Value);
        else Assert.Equal(ServiceError.NotFound, deleted.Error);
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
    [Trait("TestType", "Service unit")]
    [Trait("BusinessRule", "BR-011")]
    [Trait("TestCase", "BR-011-T02")]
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
    [Trait("TestType", "Service unit")]
    [Trait("BusinessRule", "BR-011")]
    [Trait("TestCase", "BR-011-T01")]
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
                Assert.Equal(nameof(IMovieRepository.StageInsert), name);
                staged = (MovieDTO)args![0]!;
                return (Func<int>)(() => staged!.Id);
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
                Assert.Equal(nameof(IMovieRepository.GetSummaryAsync), name);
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
                nameof(IMovieRepository.StageInsert) => (Func<int>)(() => 1),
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
            Persons = RepositoryStub.For<IPersonRepository>((_, _) => Task.FromResult<PersonDTO?>(null))
        };

        var result = await ServiceManager.Create(work).Reviews.CreateReviewAsync(7,
            new ReviewCreateDTO { ReviewerId = 99, Rating = 4 });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("ReviewerId", result.Field);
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
            Movies = RepositoryStub.For<IMovieRepository>((method, args) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetForCastAssignmentAsync), method);
                Assert.Equal(movie.Id, args![0]);
                Assert.Equal(actor.Id, args[1]);
                return Task.FromResult<bool?>(true);
            }),
            Actors = RepositoryStub.Unexpected<IActorRepository>()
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
            var name = Assert.IsType<string>(args![0]);
            staged = new GenreDTO { Name = name };
            work.PendingChanges = true;
            return (Func<GenreDTO>)(() => staged);
        });
        work.Save = () =>
        {
            Assert.True(work.InTransaction);
            staged!.Id = 12;
            return Task.FromResult(1);
        };

        var result = await ServiceManager.Create(work).Genres.CreateGenreAsync(new GenreCreateDTO { Name = "Drama" });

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
            return repository.StageInsert(Assert.IsType<ActorWrite>(args![0]));
        });
        work.Save = () => Task.FromResult(1);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceManager.Create(work).Actors.CreateActorAsync(new ActorCreateDTO { Name = "Alex", LastName = "Rivera" }));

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
            var input = Assert.IsType<ActorWrite>(args![0]);
            staged = new ActorDTO { Name = input.Name, LastName = input.LastName };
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
            new ActorCreateDTO { Name = "Alex", LastName = "Rivera" });

        Assert.True(verified);
        Assert.Equal(42, result.Value!.Id);
        Assert.Equal(1, work.SaveCalls);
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
        var result = await persons.UpdatePersonAsync(7, new PersonUpdateDTO { Name = "Alex", LastName = "Rivera" });
        Assert.Equal(ServiceError.NotFound, result.Error);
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

        var result = await repository.StageUpdateAsync(10, new PersonWrite("Alexandra", "Rivera", new DateTime(1990, 5, 12)));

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
