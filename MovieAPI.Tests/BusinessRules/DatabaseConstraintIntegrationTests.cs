using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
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
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T05")]
    public async Task DatabaseRejectsDuplicateMovieInsert()
    {
        var owner = await CreateMovieAsync(movieKey: "m01", reviewCount: 2);

        var error = await Assert.ThrowsAsync<SqlException>(() => Db.InsertMovieAsync(owner.GenreId, owner.Title));

        Assert.Equal(2601, error.Number);
        Assert.Contains("IX_MovieMetadata_Title", error.Message);
        Assert.Equal(owner.Id, await Db.MovieMetadata.Select(m => m.Id).SingleAsync());
    }

    [Fact]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T06")]
    public async Task DatabaseRejectsAnotherMoviesTitleEvenWithDifferentCapitalization()
    {
        var owner = await CreateMovieAsync(movieKey: "m01", reviewCount: 2);
        var other = await CreateMovieAsync(movieKey: "m06", reviewCount: 1);

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.RenameMovieAsync(other.Id, owner.Title.ToUpperInvariant()));

        Assert.Equal(2601, error.Number);
        Assert.Contains("IX_MovieMetadata_Title", error.Message);
        // VerifyFixtureData checks both titles, the attempted year change and all relationships.
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\u00a0")]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T07")]
    public async Task PaddingCannotBypassTitleUniqueness(string padding)
    {
        var owner = await CreateMovieAsync(movieKey: "m01");

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.InsertMovieAsync(owner.GenreId, padding + owner.Title));

        Assert.Equal(547, error.Number);
        Assert.Contains("CK_MovieMetadata_Title_Trimmed", error.Message);
        Assert.Equal(1, await Db.MovieMetadata.CountAsync());
    }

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
    [Trait("BusinessRule", "BR-008")]
    [Trait("TestCase", "BR-008-T04")]
    public async Task DatabaseAcceptsZeroAndRejectsANegativeBudget()
    {
        var movie = await CreateMovieAsync(movieKey: "m05");
        var budget = movie.Details!.Budget;
        Assert.Equal(0m, budget.Amount);

        Assert.Equal(1, await Db.UpdateBudgetAmountAsync(budget.Id, 0m));
        var error = await Assert.ThrowsAsync<SqlException>(() =>
            Db.UpdateBudgetAmountAsync(budget.Id, -0.0001m));

        Assert.Equal(547, error.Number);
        Assert.Contains("CK_Budget_Amount_NonNegative", error.Message);
        await Db.Entry(budget).ReloadAsync();
        Assert.Equal(0m, budget.Amount);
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
