using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Services;

[Trait("Priority", "Critical")]
public class ServiceInterceptorTests
{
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

    [Fact]
    public async Task RejectedWriteNeverSavesEvenWithPendingChanges()
    {
        // A failed result must prevent saving even when the change tracker reports work.
        var work = new TestUnitOfWork { PendingChanges = true };
        var genres = ServiceManager.Create(work).Genres;

        var result = await genres.CreateGenreAsync(new GenreCreateDTO { Name = " " });

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(0, work.SaveCalls);
        Assert.False(work.InTransaction);
    }
}
