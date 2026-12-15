using Microsoft.Data.SqlClient;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[VerifyFixtureData]
[Trait("TestType", "Direct SQL")]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class DatabaseConstraintIntegrationTests : DatabaseFixture
{
    [Fact]
    [Trait("BusinessRule", "BR-002")]
    [Trait("TestCase", "BR-002-T03")]
    public async Task DatabaseRejectsTheSameActorTwiceInOneCast()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        var actor = Assert.Single(movie.Actors);

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.InsertCastMemberAsync(movie.Id, actor.Id));

        Assert.Equal(2627, error.Number);
        Assert.Contains("PK_MovieActor", error.Message);
    }

    [Fact]
    [Trait("BusinessRule", "BR-004")]
    [Trait("TestCase", "BR-004-T02")]
    public async Task DatabaseRejectsMovingDetailsToAMovieThatAlreadyHasDetails()
    {
        var first = await CreateMovieAsync(movieKey: "m01");
        var second = await CreateMovieAsync(movieKey: "m02");

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.MoveDetailsAsync(second.Details!.Id, first.Id));

        Assert.Equal(2601, error.Number);
        Assert.Contains("IX_MovieDetails_MovieId", error.Message);
    }

    [Fact]
    [Trait("BusinessRule", "BR-007")]
    [Trait("TestCase", "BR-007-T02")]
    public async Task DatabaseRejectsAssigningOneBudgetToTwoMovies()
    {
        var first = await CreateMovieAsync(movieKey: "m01");
        var second = await CreateMovieAsync(movieKey: "m02");

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.AssignBudgetAsync(second.Details!.Id, first.Details!.BudgetId));

        Assert.Equal(2601, error.Number);
        Assert.Contains("IX_MovieDetails_BudgetId", error.Message);
    }

    [Fact]
    [Trait("BusinessRule", "BR-009")]
    [Trait("TestCase", "BR-009-T04")]
    public async Task DatabaseRejectsDeletingAnActorInACast()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        var actor = Assert.Single(movie.Actors);

        var error = await Assert.ThrowsAsync<SqlException>(() => Db.DeleteActorAsync(actor.Id));

        Assert.Equal(547, error.Number);
        Assert.Contains("FK_MovieActor_Actor_ActorId", error.Message);
    }

    [Fact]
    [Trait("BusinessRule", "BR-010")]
    [Trait("TestCase", "BR-010-T04")]
    public async Task DatabaseRejectsDeletingAGenreUsedByAMovie()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");

        var error = await Assert.ThrowsAsync<SqlException>(() => Db.DeleteGenreAsync(movie.GenreId));

        Assert.Equal(547, error.Number);
        Assert.Contains("FK_MovieMetadata_Genre_GenreId", error.Message);
    }
}
