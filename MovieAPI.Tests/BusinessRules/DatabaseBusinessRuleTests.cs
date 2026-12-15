using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[Trait("TestType", "EF mapping")]
[Trait("Priority", "Critical")]
public class DatabaseBusinessRuleTests
{
    // Inspect the SQL Server model without opening a connection.
    private static IModel GetModel()
    {
        var options = new DbContextOptionsBuilder<MovieContext>().UseSqlServer().Options;
        using var context = new MovieContext(options);
        // EF keeps check constraints in the design-time model.
        return context.GetService<IDesignTimeModel>().Model;
    }

    [Fact]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T04")]
    public void MovieTitlesHaveAUniqueIndexAcrossAllMovies()
    {
        var movies = GetModel().FindEntityType(typeof(MovieMetadata))!;
        var index = Assert.Single(movies.GetIndexes(), i => i.GetDatabaseName() == "IX_MovieMetadata_Title");
        Assert.True(index.IsUnique);
        Assert.Null(index.GetFilter());
        Assert.Equal(nameof(MovieMetadata.Title), Assert.Single(index.Properties).Name);
    }

    [Fact]
    [Trait("BusinessRule", "BR-002")]
    [Trait("TestCase", "BR-002-T02")]
    public void MovieAndActorTogetherFormTheCastKey()
    {
        var key = GetModel().FindEntityType("MovieActor")!.FindPrimaryKey()!;
        Assert.Equal(new[] { "ActorId", "MovieId" }, key.Properties.Select(p => p.Name).Order());
    }

    [Fact]
    [Trait("BusinessRule", "BR-004")]
    [Trait("TestCase", "BR-004-T01")]
    public void MovieCanHaveOnlyOneDetailsRecord()
    {
        AssertUniqueDetailsIndex(nameof(MovieDetails.MovieId));
    }

    [Fact]
    [Trait("BusinessRule", "BR-007")]
    [Trait("TestCase", "BR-007-T01")]
    public void TwoDetailsRecordsCannotShareABudget()
    {
        AssertUniqueDetailsIndex(nameof(MovieDetails.BudgetId));
    }

    private static void AssertUniqueDetailsIndex(string column)
    {
        var details = GetModel().FindEntityType(typeof(MovieDetails))!;
        Assert.Contains(details.GetIndexes(), index =>
            index.IsUnique && index.Properties.Count == 1 && index.Properties[0].Name == column);
    }

    [Fact]
    [Trait("BusinessRule", "BR-008")]
    [Trait("TestCase", "BR-008-T03")]
    public void BudgetHasANonNegativeAmountConstraint()
    {
        var budget = GetModel().FindEntityType(typeof(Budget))!;
        Assert.Contains(budget.GetCheckConstraints(), check => check.Name == "CK_Budget_Amount_NonNegative");
    }

    [Fact]
    [Trait("BusinessRule", "BR-009")]
    [Trait("TestCase", "BR-009-T03")]
    public void CastMembershipRestrictsActorDeletion()
    {
        var cast = GetModel().FindEntityType("MovieActor")!;
        var actor = Assert.Single(cast.GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(Actor));
        Assert.Equal(DeleteBehavior.Restrict, actor.DeleteBehavior);
    }

    [Fact]
    [Trait("BusinessRule", "BR-010")]
    [Trait("TestCase", "BR-010-T03")]
    public void MoviesRestrictGenreDeletion()
    {
        var movies = GetModel().FindEntityType(typeof(MovieMetadata))!;
        var genre = Assert.Single(movies.GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(Genre));
        Assert.Equal(DeleteBehavior.Restrict, genre.DeleteBehavior);
    }
}
