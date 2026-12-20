using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Data.Repositories;
using MovieAPI.Services;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("TestType", "Service integration")]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class MovieRuleIntegrationTests : DatabaseFixture
{
    [Fact]
    [Trait("BusinessRule", "BR-011")]
    [Trait("TestCase", "BR-011-T07")]
    public async Task ConcurrentGenreCreatesLeaveOneUnambiguousName()
    {
        await using var first = CreateContext();
        await using var second = CreateContext();
        var results = await Task.WhenAll(
            ServiceManager.Create(TestPersistence.Work(first)).Genres.CreateGenreAsync(new() { Name = "Drama" }),
            ServiceManager.Create(TestPersistence.Work(second)).Genres.CreateGenreAsync(new() { Name = "DRAMA" }));

        var saved = Assert.Single(results, r => r.IsSuccess);
        var conflict = Assert.Single(results, r => r.Error == ServiceError.Conflict);
        Assert.Equal(nameof(Genre.Name), conflict.Field);
        Assert.Equal(ErrorMessages.GenreNameInUse, conflict.Message);
        var found = await TestPersistence.Work(Db).Genres.GetGenreByNameAsync("drama");
        Assert.Equal(saved.Value!.Id, found!.Id);
    }

    [Fact]
    [Trait("BusinessRule", "BR-010")]
    [Trait("TestCase", "BR-010-T01")]
    public async Task GenreInUseCannotBeDeleted()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var genres = ServiceManager.Create(work).Genres;

        var result = await genres.DeleteGenreAsync(movie.GenreId);

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(ErrorMessages.GenreInUse, result.Message);
        Assert.False(work.HasPendingChanges());
        Assert.True(await Db.Genre.AnyAsync(g => g.Id == movie.GenreId));
        var unused = await genres.CreateGenreAsync(new GenreCreateDTO { Name = "Unused" });
        Assert.True((await genres.DeleteGenreAsync(unused.Value!.Id)).IsSuccess);
        Assert.Equal(ServiceError.NotFound, (await genres.DeleteGenreAsync(unused.Value.Id)).Error);
    }

    [Theory]
    [Trait("BusinessRule", "BR-009")]
    [Trait("TestCase", "BR-009-T01")]
    [InlineData(null)]
    [InlineData(ServiceError.NotFound)]
    [InlineData(ServiceError.Conflict)]
    public async Task ActorDeletionSavesOnlyForDeletedOutcome(ServiceError? expected)
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        var actor = movie.Actors.Single();
        if (expected is null)
        {
            movie.Actors.Clear();
            await Db.SaveChangesAsync();
        }
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var actors = ServiceManager.Create(work).Actors;
        var id = expected == ServiceError.NotFound ? int.MaxValue : actor.Id;

        var result = await actors.DeleteActorAsync(id);
        Assert.Equal(expected, result.Error);
        if (result.IsSuccess) Assert.True(result.Value);
        if (expected == ServiceError.Conflict) Assert.Equal(ErrorMessages.ActorHasMovies(id), result.Message);
        Assert.False(work.HasPendingChanges());
        Assert.Equal(expected.HasValue, await Db.Actor.AnyAsync(a => a.Id == actor.Id));
        if (expected == ServiceError.Conflict)
            Assert.True(await Db.Actor.AnyAsync(a => a.Id == actor.Id && a.Movies.Any(m => m.Id == movie.Id)));
    }

    [Fact]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T03")]
    public async Task MovieCanChangeTheCapitalizationOfItsOwnTitle()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        var newTitle = movie.Title.ToUpperInvariant();
        Assert.NotEqual(movie.Title, newTitle);
        await using var request = CreateContext();
        var movies = ServiceManager.Create(TestPersistence.Work(request)).Movies;

        var patch = new MoviePatch { Title = new(newTitle) };
        var result = await movies.PatchMovieAsync(movie.Id, patch);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(newTitle, (await ReadMovieAsync(movie.Id)).Title);
    }

    [Fact]
    [Trait("BusinessRule", "BR-002")]
    [Trait("TestCase", "BR-002-T04")]
    public async Task OnePersonCanHaveTwoActorAliasesInTheSameCast()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        var first = Assert.Single(movie.Actors);
        first.StageName = "Lina North";
        var second = new Actor { Person = first.Person, StageName = "L. West" };
        Db.Actor.Add(second);
        await Db.SaveChangesAsync();

        await using var request = CreateContext();
        var actors = ServiceManager.Create(TestPersistence.Work(request)).Actors;
        var added = await actors.AddActorToMovieAsync(movie.Id, second.Id);
        Assert.True(added.IsSuccess, added.Message);

        var repeat = await actors.AddActorToMovieAsync(movie.Id, second.Id);
        Assert.Equal(ServiceError.Conflict, repeat.Error);
        Assert.Equal(ErrorMessages.ActorAlreadyAssigned, repeat.Message);

        var saved = await ReadMovieAsync(movie.Id);
        Assert.Equal(2, saved.Actors.Count);
        Assert.Contains(saved.Actors, actor => actor.Id == first.Id && actor.StageName == first.StageName);
        Assert.Contains(saved.Actors, actor => actor.Id == second.Id && actor.StageName == second.StageName);
        var personIds = await Db.Actor.Where(actor => actor.Movies.Any(m => m.Id == movie.Id))
            .Select(actor => actor.Person.Id).ToArrayAsync();
        Assert.Equal(new[] { first.Person.Id, first.Person.Id }, personIds);
    }

    [Fact]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T01")]
    public async Task DocumentaryKeepsItsFirstNineActorsAndAcceptsOnlyTheTenth()
    {
        var films = await CreateMoviesAsync("CastLimits");
        var documentary = films.Single(movie => movie.Genre.Name == "Documentary");
        var drama = films.Single(movie => movie.Genre.Name == "Drama");
        var original = documentary.Actors.Select(actor => actor.Id).ToArray();
        var candidates = drama.Actors.Select(actor => actor.Id).Except(original).ToArray();
        Assert.Equal(9, original.Length);
        Assert.Equal(2, candidates.Length);
        await using var request = CreateContext();
        var actors = ServiceManager.Create(TestPersistence.Work(request)).Actors;

        var tenth = await actors.AddActorToMovieAsync(documentary.Id, candidates[0]);
        Assert.True(tenth.IsSuccess, tenth.Message);

        var eleventh = await actors.AddActorToMovieAsync(documentary.Id, candidates[1]);
        Assert.Equal(ServiceError.Conflict, eleventh.Error);
        Assert.Equal(ErrorMessages.GenreActorLimitReached("Documentary", 10), eleventh.Message);
        var saved = await ReadMovieAsync(documentary.Id);
        Assert.Equal(original.Append(candidates[0]).Order(), saved.Actors.Select(actor => actor.Id).Order());
    }

    [Fact]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T02")]
    public async Task DramaWithElevenActorsCannotBecomeADocumentary()
    {
        var films = await CreateMoviesAsync("CastLimits");
        var drama = films.Single(movie => movie.Genre.Name == "Drama");
        var documentary = films.Single(movie => movie.Genre.Name == "Documentary");
        Assert.Equal(11, drama.Actors.Count);
        await using var request = CreateContext();
        var movies = ServiceManager.Create(TestPersistence.Work(request)).Movies;

        var patch = new MoviePatch { GenreId = new(documentary.GenreId) };
        var result = await movies.PatchMovieAsync(drama.Id, patch);

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(ErrorMessages.DocumentaryActorLimitReached(10), result.Message);
        var saved = await ReadMovieAsync(drama.Id);
        Assert.Equal(drama.GenreId, saved.GenreId);
        Assert.Equal(11, saved.Actors.Count);
    }

    [Theory]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T01")]
    [InlineData("m08", "SEK")]
    [InlineData("m05", "USD")]
    [InlineData("m03", "EUR")]
    public async Task DocumentaryAcceptsOneMillionAndRejectsTheNextAmount(string movieKey, string currency)
    {
        var movie = await CreateMovieAsync(movieKey: movieKey);
        Assert.Equal("Documentary", movie.Genre.Name);
        Assert.Equal(currency, movie.Details!.Budget.Currency.Name);
        await using var request = CreateContext();
        var movies = ServiceManager.Create(TestPersistence.Work(request)).Movies;

        var atLimit = await SetBudgetAsync(movies, movie.Id, 1_000_000m);
        Assert.True(atLimit.IsSuccess, atLimit.Message);

        var overLimit = await SetBudgetAsync(movies, movie.Id, 1_000_000.0001m);
        Assert.Equal(ServiceError.Validation, overLimit.Error);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded(currency, 1_000_000m), overLimit.Message);
        var saved = await ReadMovieAsync(movie.Id);
        Assert.Equal(currency, saved.Currency);
        Assert.Equal(1_000_000m, saved.BudgetAmount);
    }

    [Fact]
    [Trait("BusinessRule", "BR-008")]
    [Trait("TestCase", "BR-008-T02")]
    public async Task BudgetCanBeReducedToZeroButCannotBecomeNegative()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var movies = ServiceManager.Create(TestPersistence.Work(request)).Movies;

        var zero = await SetBudgetAsync(movies, movie.Id, 0m);
        Assert.True(zero.IsSuccess, zero.Message);

        var negative = await SetBudgetAsync(movies, movie.Id, -0.0001m);
        Assert.Equal(ServiceError.Validation, negative.Error);
        Assert.Equal(ErrorMessages.BudgetAmountNegative, negative.Message);
        Assert.Equal(0m, (await ReadMovieAsync(movie.Id)).BudgetAmount);
    }

    private static Task<ServiceResult<MovieDTO>> SetBudgetAsync(IMovieService movies, int id, decimal amount)
    {
        var patch = new MoviePatch { BudgetAmount = new(amount) };
        return movies.PatchMovieAsync(id, patch);
    }

    private async Task<MovieDTO> ReadMovieAsync(int movieId)
    {
        await using var readDb = CreateContext();
        var saved = await TestPersistence.Movies(readDb).GetDetailsAsync(movieId);
        Assert.NotNull(saved);
        return saved;
    }
}
