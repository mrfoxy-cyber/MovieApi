using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Errors;
using MovieAPI.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Services;

[Trait("Priority", "Critical")]
public class ServiceInterceptorTests
{
    [Fact]
    public async Task CachedHandlersUseTheCurrentScopeAndPropagateSynchronousErrors()
    {
        var error = new InvalidOperationException("Staging failed");
        var first = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((_, _) => throw error)
        };
        var second = new TestUnitOfWork
        {
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                (Func<GenreDTO>)(() => new GenreDTO { Id = 17, Name = "Comedy" }))
        };
        var one = ServiceManager.Create(first).Genres;
        var two = ServiceManager.Create(second).Genres;
        var request = new GenreCreateDTO { Name = "Comedy" };
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => one.CreateGenreAsync(request)));
        Assert.Equal(17, (await two.CreateGenreAsync(request)).Value!.Id);
        Assert.False(first.InTransaction);
        Assert.False(second.InTransaction);
        Assert.Equal(0, first.SaveCalls);
        Assert.Equal(0, second.SaveCalls);
    }

    [Theory]
    [InlineData(ServiceError.Validation)]
    [InlineData(ServiceError.Conflict)]
    public async Task SaveErrorsKeepAllFieldsAndSkipDeferredCompletion(ServiceError expected)
    {
        var errors = new Dictionary<string, string[]> { ["Name"] = ["First"], ["Id"] = ["Second"] };
        Exception failure = expected == ServiceError.Validation
            ? new BusinessRuleValidationException("Invalid", "Name") { Errors = errors }
            : new BusinessRuleConflictException("Invalid", field: "Name") { Errors = errors };
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Genres = RepositoryStub.For<IGenreRepository>((_, _) =>
                (Func<GenreDTO>)(() => throw new InvalidOperationException("Premature completion"))),
            Save = () => Task.FromException<int>(failure)
        };
        var result = await ServiceManager.Create(work).Genres.CreateGenreAsync(new() { Name = "Comedy" });
        Assert.Equal(expected, result.Error);
        Assert.Equal("Name", result.Field);
        Assert.Equal(errors, result.Errors);
        Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.False(work.InTransaction);
    }

    [Fact]
    public async Task OnlyCompletedSuccessCanReturnAValueIncludingFalseOrNull()
    {
        var failed = ServiceResult<bool>.Failure(ServiceError.NotFound, "Missing");
        Assert.Throws<InvalidOperationException>(() => failed.Value);

        var pending = ServiceResult<bool>.SuccessAfterSave(() => false);
        Assert.Throws<InvalidOperationException>(() => pending.Value);
        await pending.CompleteAfterSaveAsync(1);
        Assert.False(pending.Value);
        Assert.Null(ServiceResult<string?>.Success(null).Value);
    }

    [Theory]
    [InlineData("Comedy", 1)]
    [InlineData("Drama", 0)]
    public async Task SuccessfulWriteSavesOnlyPendingChanges(string name, int expectedSaves)
    {
        var work = new TestUnitOfWork();
        var genre = new GenreDTO { Id = 1, Name = "Drama" };
        work.Genres = RepositoryStub.For<IGenreRepository>((method, args) =>
        {
            Assert.True(work.InTransaction);
            if (method == nameof(IGenreRepository.GetGenreAsync))
                return Task.FromResult(genre);

            Assert.Equal(nameof(IGenreRepository.StageUpdateAsync), method);
            var updatedName = Assert.IsType<string>(args![1]);
            work.PendingChanges = genre.Name != updatedName;
            genre.Name = updatedName;
            return Task.FromResult(genre);
        });
        work.Save = () =>
        {
            Assert.True(work.InTransaction);
            Assert.True(work.PendingChanges);
            return Task.FromResult(1);
        };

        var genres = ServiceManager.Create(work).Genres;
        var result = await genres.UpdateGenreAsync(genre.Id, new GenreUpdateDTO { Name = name });

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedSaves, work.SaveCalls);
        Assert.False(work.InTransaction);
    }

    [Theory]
    [InlineData(true, ServiceError.Validation, ErrorMessages.GenreNameRequired, nameof(GenreDTO.Name))]
    [InlineData(false, ServiceError.NotFound, ErrorMessages.GenreNotFound, null)]
    public async Task BlankRenameChecksExistenceBeforeValidationAndNeverStages(
        bool exists, ServiceError expected, string message, string? field)
    {
        var work = new TestUnitOfWork { PendingChanges = true };
        work.Genres = RepositoryStub.For<IGenreRepository>((method, _) =>
        {
            Assert.Equal(nameof(IGenreRepository.GetGenreAsync), method);
            return Task.FromResult(exists ? new GenreDTO { Id = 7, Name = "Drama" } : null);
        });

        var result = await ServiceManager.Create(work).Genres.UpdateGenreAsync(7, new GenreUpdateDTO { Name = " \t" });

        Assert.Equal(expected, result.Error);
        Assert.Equal(message, result.Message);
        Assert.Equal(field, result.Field);
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task RejectedWriteNeverSavesEvenWithPendingChanges()
    {
        // A failed result must prevent saving even when the change tracker reports work.
        var work = new TestUnitOfWork { PendingChanges = true };
        var genres = ServiceManager.Create(work).Genres;

        var result = await genres.CreateGenreAsync(new GenreCreateDTO { Name = " " });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(nameof(GenreDTO.Name), result.Field);
        Assert.Equal(ErrorMessages.GenreNameRequired, result.Message);
        Assert.Equal(0, work.SaveCalls);
        Assert.False(work.InTransaction);
    }
}
