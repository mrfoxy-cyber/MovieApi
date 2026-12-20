using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;
using MovieAPI.Tests.Fixtures;
using Xunit;
using Xunit.Sdk;

namespace MovieAPI.Tests.MetaTests.Assertions;

[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class CriticalAssertsTests
{
    [Theory]
    [InlineData("actor", "actors")]
    [InlineData("reviewer", "reviews")]
    [InlineData("same-name reviewer", "reviews")]
    [InlineData("rating", "reviews")]
    [InlineData("comment", "reviews")]
    [InlineData("rename", "actors")]
    public async Task DetectsChangesWithTheSameCountAndStillCleansUp(string change, string relationship)
    {
        var failure = await RunAsync(new CheckedFixture(), change);

        var error = Assert.IsType<XunitException>(failure);
        Assert.Contains($"Unexpected {relationship}", error.Message);
    }

    [Fact]
    public async Task CriticalChecksAloneAllowAValidRename()
    {
        Assert.Null(await RunAsync(new RulesOnlyFixture(), "rename"));
    }

    [Fact]
    [SkipNameFor("p01")]
    public async Task RenameExceptionAppliesToBothCastAndReviewerNames()
    {
        Assert.Null(await RunAsync(new RenameFixture(), "rename"));
    }

    [Fact]
    public async Task SameFixtureRejectsRenameWithoutMethodException()
    {
        var failure = await RunAsync(new RenameFixture(), "rename");
        Assert.Contains("Unexpected actors", Assert.IsType<XunitException>(failure).Message);
    }

    [Theory]
    [SkipNameFor("p01")]
    [InlineData("other person", "Unexpected actors")]
    [InlineData("comment", "Unexpected reviews")]
    [InlineData("birth date", "Unexpected actors")]
    [InlineData("movie title", "MovieMetadata")]
    [InlineData("documentary limits", "BR-005")]
    public async Task NameExceptionLeavesOtherChecksEnabled(string change, string message)
    {
        var failure = await RunAsync(new RenameFixture(), change);
        Assert.Contains(message, Assert.IsAssignableFrom<XunitException>(failure).Message);
    }

    [Fact]
    public async Task CriticalChecksCatchUnsupportedCountriesEvenWhenTheUnitOfWorkWasBypassed()
    {
        var failure = await RunAsync(new RulesOnlyFixture(), "viewing country");
        Assert.Contains("BR-012 unsupported viewing country QQ", Assert.IsAssignableFrom<XunitException>(failure).Message);
    }

    [Fact]
    public async Task CriticalChecksCatchInvalidDocumentariesWithoutFixtureVerification()
    {
        var failure = await RunAsync(new RulesOnlyFixture(), "documentary limits");
        var error = Assert.IsAssignableFrom<XunitException>(failure);
        Assert.Contains("BR-005", error.Message);
        Assert.Contains("BR-006", error.Message);
    }

    // Capture only deliberate assertion failures. SQL errors must reach xUnit with their stack trace.
    private static async Task<XunitException?> RunAsync(Probe fixture, string change)
    {
        XunitException? failure = null;
        await fixture.InitializeAsync();
        try
        {
            await fixture.ChangeAsync(change);
        }
        finally
        {
            try
            {
                await fixture.DisposeAsync();
            }
            catch (XunitException assertion)
            {
                failure = assertion;
            }
        }
        Assert.False(await fixture.DatabaseExistsAsync());
        return failure;
    }

    [VerifyFixtureData]
    private sealed class CheckedFixture : Probe;

    [CriticalAsserts]
    private sealed class RulesOnlyFixture : Probe;

    [CriticalAsserts]
    [VerifyFixtureData]
    private sealed class RenameFixture : Probe;

    private abstract class Probe : DatabaseFixture
    {
        public async Task ChangeAsync(string change)
        {
            var movie = await CreateMovieAsync(movieKey: "m01", reviewCount: 2);
            var review = movie.Reviews.First();
            switch (change)
            {
                case "rename":
                    Assert.Contains(movie.Actors, actor => actor.Person == review.Reviewer);
                    review.Reviewer.Name = "Bob";
                    review.Reviewer.LastName = "Jones";
                    break;
                case "other person":
                    movie.Reviews.Last().Reviewer.Name = "Changed";
                    break;
                case "birth date":
                    review.Reviewer.BirthDate = new DateTime(1990, 1, 1);
                    break;
                case "movie title":
                    movie.Title += " Changed";
                    break;
                case "viewing country":
                    movie.AgeOverrides.Add(new MovieAgeOverride { CountryCode = "QQ", MinimumAge = 7 });
                    break;
                case "documentary limits":
                    var documentary = await CreateMovieAsync(movieKey: "m02");
                    documentary.Details!.Budget.Currency = new Currencies { Name = "GBP" };
                    documentary.Details.Budget.Amount = 1_000_001m;
                    while (documentary.Actors.Count < 11)
                        documentary.Actors.Add(new Actor { Person = new Person { Name = "Extra", LastName = "Actor" } });
                    break;
                case "actor":
                    movie.Actors.Remove(movie.Actors.First());
                    movie.Actors.Add(new Actor { Person = new Person { Name = "Another", LastName = "Actor" } });
                    break;
                case "reviewer":
                    review.Reviewer = new Person { Name = "Another", LastName = "Reviewer" };
                    break;
                case "same-name reviewer":
                    review.Reviewer = new Person { Name = review.Reviewer.Name, LastName = review.Reviewer.LastName };
                    break;
                case "rating":
                    review.Rating = review.Rating == Rating.Good ? Rating.Fair : Rating.Good;
                    break;
                case "comment":
                    review.Comment += " Changed";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(change));
            }
            await Db.SaveChangesAsync();
            if (change == "rename")
            {
                await using var readDb = CreateContext();
                var renamed = await readDb.Set<Person>().FindAsync(review.ReviewerId);
                Assert.Equal("Bob", renamed!.Name);
                Assert.Equal("Jones", renamed.LastName);
            }
        }

        public async Task<bool> DatabaseExistsAsync()
        {
            await using var db = CreateContext();
            return await db.Database.CanConnectAsync();
        }
    }
}
