using MovieAPI.Presentation;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Services;

[Trait("Priority", "Critical")]
public class MoviePatchTests
{
    [Fact]
    public void MappingPreservesExplicitNullsAndTheLastReplacementAcrossAliases()
    {
        var document = new JsonPatchDocument<MovieDTO>([], System.Text.Json.JsonSerializerOptions.Web);
        document.Replace(m => m.Country, null);
        document.Replace(m => m.Year, 1990);
        document.Operations.Add(new("replace", "/movie/year", null, 2001));
        document.Operations.Add(new("replace", "/details/synopsis", null, null));

        var patch = MoviePatchMapper.Map(document);

        Assert.Null(patch.InputError);
        Assert.Null(patch.Country!.Value);
        Assert.Equal(2001, patch.Year!.Value);
        Assert.Null(patch.Synopsis!.Value);
        Assert.True(patch.ChangesDetails);
        Assert.Null(patch.Title);
        Assert.Null(patch.CurrencyId);
    }

    [Fact]
    public async Task MissingMovieStillTakesPrecedenceOverAnInvalidOperation()
    {
        var work = new TestUnitOfWork
        {
            Movies = RepositoryStub.For<IMovieRepository>((method, _) =>
            {
                Assert.Equal(nameof(IMovieRepository.GetSummaryAsync), method);
                return Task.FromResult<MovieDTO?>(null);
            })
        };
        var document = new JsonPatchDocument<MovieDTO>();
        document.Remove(movie => movie.Year);
        var patch = MoviePatchMapper.Map(document);
        Assert.NotNull(patch.InputError);

        var result = await ServiceManager.Create(work).Movies.PatchMovieAsync(42, patch);

        Assert.Equal(ServiceError.NotFound, result.Error);
        Assert.Equal(0, work.SaveCalls);
    }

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
                Assert.Equal(nameof(IMovieRepository.GetSummaryAsync), method);
                return Task.FromResult<MovieDTO?>(movie);
            })
        };
        var patch = new JsonPatchDocument<MovieDTO>();
        patch.Replace(dto => dto.Duration, 150);
        patch.Operations.Add(new(operation, "/year", "/duration", "not a number"));

        var result = await ServiceManager.Create(work).Movies.PatchMovieAsync(movie.Id, MoviePatchMapper.Map(patch));

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal((2024, 120), (movie.Year, movie.Duration));
        Assert.Equal(0, work.SaveCalls);
    }
}
