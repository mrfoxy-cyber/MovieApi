using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Services;

[Trait("Priority", "Critical")]
public class MoviePatchTests
{
    [Theory]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("copy")]
    [InlineData("move")]
    [InlineData("test")]
    [InlineData("replace")]
    public async Task InvalidOperationOrValueDoesNotChangeTheMovieOrSave(string operation)
    {
        var movie = new MovieDTO
        {
            Id = 7, Title = "Original", Year = 2024, Duration = 120, GenreId = 1, Genre = "Drama"
        };
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((method, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetDetailsAsync), method);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        var patch = new JsonPatchDocument<MovieDTO>();
        patch.Replace(dto => dto.Duration, 150);
        patch.Operations.Add(new(operation, "/year", "/duration", "not a number"));

        var result = await ServiceManager.Create(work).Movies.PatchMovieAsync(movie.Id, patch);

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal((2024, 120), (movie.Year, movie.Duration));
        Assert.Equal(0, work.SaveCalls);
    }
}
