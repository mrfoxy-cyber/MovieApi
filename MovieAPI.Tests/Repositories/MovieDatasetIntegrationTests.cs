using MovieAPI.Data.Repositories;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Repositories;

[CriticalAsserts]
[VerifyFixtureData]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class MovieDatasetIntegrationTests : DatabaseFixture
{
    [Fact]
    public async Task LookupCanSkipStoredDetailsAndKeepCastAndReviews()
    {
        var movie = await CreateMovieAsync(movieKey: "m01", reviewCount: 1);
        Assert.NotNull(movie.Details);
        await using var readDb = CreateContext();
        var saved = await TestPersistence.Movies(readDb).GetDetailsAsync(movie.Id, withDetails: false);

        Assert.NotNull(saved);
        Assert.Equal(movie.Title, saved.Title);
        Assert.Equal(movie.GenreId, saved.GenreId);
        Assert.Null(saved.Synopsis);
        Assert.Null(saved.LanguageId);
        Assert.Null(saved.Language);
        Assert.Null(saved.BudgetAmount);
        Assert.Null(saved.CurrencyId);
        Assert.Null(saved.Currency);
        Assert.NotEmpty(saved.Actors);
        Assert.Single(saved.Reviews);
    }

    [Fact]
    [SkipNameFor("p01")]
    public async Task RenameAppearsInBothCastAndReviews()
    {
        var movie = await CreateMovieAsync(movieKey: "m01", reviewCount: 1);
        var person = movie.Reviews.Single().Reviewer;
        person.Name = "Bob";
        await Db.SaveChangesAsync();

        await using var readDb = CreateContext();
        var saved = await TestPersistence.Movies(readDb).GetDetailsAsync(movie.Id);
        Assert.NotNull(saved);
        var actor = movie.Actors.Single(a => a.Person.Id == person.Id);
        Assert.Equal("Bob", saved.Actors.Single(a => a.Id == actor.Id).Name);
        Assert.Equal($"Bob {person.LastName}", Assert.Single(saved.Reviews).ReviewerName);
    }

    public static IEnumerable<object[]> Datasets =>
        FixtureReader.Load<MovieDatasetRow>()
            .Select(row => row.Dataset)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(Datasets))]
    public async Task RepositoryReadsTheSavedDatasetThroughTheMovieView(string dataset)
    {
        var movies = await CreateMoviesAsync(dataset);
        var rows = FixtureReader.Load<MovieDatasetRow>()
            .Where(row => string.Equals(row.Dataset, dataset, StringComparison.OrdinalIgnoreCase))
            .OrderBy(row => row.MovieKey, StringComparer.OrdinalIgnoreCase).ToArray();
        var films = FixtureReader.Load<MovieRow>().ToDictionary(row => row.MovieKey, StringComparer.OrdinalIgnoreCase);
        var cast = FixtureReader.Load<MovieCastRow>().ToLookup(row => row.MovieKey, StringComparer.OrdinalIgnoreCase);

        await using var readDb = CreateContext();
        var repository = TestPersistence.Movies(readDb);
        Assert.Equal(rows.Length, movies.Count);
        for (var i = 0; i < rows.Length; i++)
        {
            var expected = films[rows[i].MovieKey];
            var saved = await repository.GetDetailsAsync(movies[i].Id);
            Assert.NotNull(saved);
            Assert.Equal(expected.Title, saved.Title);
            Assert.Equal(expected.Year, saved.Year);
            Assert.Equal(expected.Duration, saved.Duration);
            if (expected.Country.Length == 0)
                Assert.Null(saved.Country);
            else
                Assert.Equal(expected.Country, saved.Country);
            Assert.Equal(expected.Genre, saved.Genre);
            Assert.Equal(expected.Synopsis, saved.Synopsis);
            Assert.Equal(expected.Language, saved.Language);
            Assert.Equal(expected.BudgetAmount, saved.BudgetAmount);
            Assert.Equal(expected.Currency, saved.Currency);
            Assert.Equal(rows[i].ReviewCount, saved.Reviews.Count);
            Assert.Equal(cast[expected.MovieKey].Count(), saved.Actors.Count);
        }
    }
}
