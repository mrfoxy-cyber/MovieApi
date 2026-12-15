using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Data.Repositories;
using MovieAPI.Services;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

// After each conflict, compare every seeded row and each movie's cast and reviews with the original fixture.
[CriticalAsserts]
[VerifyFixtureData]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class MovieTitleConflictIntegrationTests : DatabaseFixture
{
    [Fact]
    [Trait("TestType", "Service integration")]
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
    [Trait("TestType", "Service integration")]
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

    [Fact]
    [Trait("TestType", "EF write")]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T08")]
    public async Task DuplicateTitleAtSaveRollsBackAndIdentifiesTheTitleField()
    {
        var owner = await CreateMovieAsync(movieKey: "m01");
        var other = await CreateMovieAsync(movieKey: "m06");
        await using var request = CreateContext();
        var work = new UnitOfWork(request);

        var conflict = await Assert.ThrowsAsync<BusinessRuleConflictException>(() =>
            work.ExecuteInTransactionAsync(async () =>
            {
                var movie = await request.MovieMetadata.SingleAsync(m => m.Id == other.Id);
                movie.Year++;
                movie.Title = owner.Title;
                return await work.SaveChangesAsync();
            }));

        Assert.Equal(nameof(MovieDTO.Title), conflict.Field);
        Assert.Equal(ErrorMessages.MovieTitleInUse, conflict.Message);
        Assert.False(work.HasPendingChanges());
    }

    [Fact]
    [Trait("TestType", "Service integration")]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T09")]
    public async Task OversizedTitleIsRejectedBeforeSaving()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var movies = ServiceManager.Create(new UnitOfWork(request)).Movies;
        var patch = new JsonPatchDocument<MovieDTO>();
        patch.Replace(m => m.Title, new string('a', MovieMetadata.MaxTitleLength + 1));

        var result = await movies.PatchMovieAsync(movie.Id, patch);

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(nameof(MovieDTO.Title), result.Field);
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T10")]
    public async Task TwoRequestsCannotClaimTheSameMaximumLengthTitle()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        var title = new string('A', MovieMetadata.MaxTitleLength);
        var request = new MovieCreateDTO
        {
            Title = title, GenreId = movie.GenreId, Year = movie.Year, Duration = movie.Duration
        };
        await using var first = CreateContext();
        await using var second = CreateContext();
        await first.Database.OpenConnectionAsync();
        await second.Database.OpenConnectionAsync();

        var results = await Task.WhenAll(
            ServiceManager.Create(new UnitOfWork(first)).Movies.CreateMovieAsync(request),
            ServiceManager.Create(new UnitOfWork(second)).Movies.CreateMovieAsync(request));

        Assert.Single(results, result => result.IsSuccess);
        var conflict = Assert.Single(results, result => result.Error == ServiceError.Conflict);
        Assert.Equal(nameof(MovieDTO.Title), conflict.Field);
        Assert.Equal(1, await Db.MovieMetadata.CountAsync(m => m.Title == title));
    }
}
