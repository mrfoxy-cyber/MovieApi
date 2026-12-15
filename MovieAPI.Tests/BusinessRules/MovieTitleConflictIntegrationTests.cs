using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Data.Repositories;
using MovieAPI.Services;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

// After each conflict, compare every seeded row and each movie's cast and reviews with the original fixture.
[CriticalAsserts]
[VerifyFixtureData]
[Trait("TestType", "Service integration")]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class MovieTitleConflictIntegrationTests : DatabaseFixture
{
    [Fact]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T01")]
    public async Task DuplicateCreatePreservesTheOriginalMovie()
    {
        var owner = await CreateMovieAsync(movieKey: "m01", reviewCount: 2);
        await using var request = CreateContext();
        var movies = ServiceManager.Create(new UnitOfWork(request)).Movies;

        var result = await movies.CreateMovieAsync(new MovieCreateDTO
        {
            Title = $" {owner.Title} ",
            GenreId = owner.GenreId,
            Year = owner.Year + 1,
            Duration = owner.Duration + 60,
            Country = "Canada",
            Synopsis = "A different film with the same title.",
            LanguageId = owner.Details!.LanguageId,
            BudgetAmount = owner.Details.Budget.Amount + 100m,
            CurrencyId = owner.Details.Budget.CurrencyId
        });

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(nameof(MovieDTO.Title), result.Field);
        Assert.Equal(owner.Id, await Db.MovieMetadata.Select(movie => movie.Id).SingleAsync());
    }

    [Theory]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T02")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    public async Task DuplicateRenamePreservesBothMovies(string operation)
    {
        var owner = await CreateMovieAsync(movieKey: "m01", reviewCount: 2);
        var other = await CreateMovieAsync(movieKey: "m06", reviewCount: 1);
        await using var request = CreateContext();
        var movies = ServiceManager.Create(new UnitOfWork(request)).Movies;

        ServiceResult<MovieDTO> result;
        if (operation == "PUT")
        {
            result = await movies.UpdateMovieAsync(other.Id, new MovieUpdateDTO
            {
                Title = $" {owner.Title} ", GenreId = other.GenreId,
                Year = other.Year + 1, Duration = other.Duration
            });
        }
        else
        {
            var patch = new JsonPatchDocument<MovieDTO>();
            patch.Replace(movie => movie.Year, other.Year + 1);
            patch.Replace(movie => movie.Title, $" {owner.Title} ");
            result = await movies.PatchMovieAsync(other.Id, patch);
        }

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(nameof(MovieDTO.Title), result.Field);
        Assert.Equal(2, await Db.MovieMetadata.CountAsync());
    }
}
