using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.MetaTests.FixtureData;

[Trait("Priority", "Normal")]
public class MovieFixtureTests
{
    [Fact]
    public void MovieAndReviewCountsCanBeSelectedIndependently()
    {
        var fixtures = new MovieFixtures();
        var movies = fixtures.CreateMovies("documentaries", movieCount: 2);

        Assert.Equal(2, movies.Length);
        Assert.Same(movies[0].Genre, movies[1].Genre);
        Assert.NotSame(movies[0].Details!.Budget, movies[1].Details!.Budget);

        var single = fixtures.CreateMovie(movieKey: "m02", reviewCount: 1);
        Assert.Equal(movies[0].Title, single.Title);
        Assert.Single(single.Reviews);
    }

    [Fact]
    public void UnknownKeysAndExcessiveCountsFailDuringSetup()
    {
        var fixtures = new MovieFixtures();
        Assert.Throws<InvalidDataException>(() => fixtures.CreateMovie(movieKey: "missing"));
        Assert.Throws<InvalidDataException>(() => fixtures.CreateMovies("missing"));
        Assert.Throws<ArgumentOutOfRangeException>(() => fixtures.CreateMovies("Drama", movieCount: 99));
    }

    [Theory]
    [InlineData("missing", "p01", "MovieKey")]
    [InlineData("m01", "missing", "PersonKey")]
    public void MissingCastReferencesIdentifyTheFileAndKey(string movieKey, string personKey, string column)
    {
        var people = PersonRow.Index([new PersonRow("p01", "Sam", "Lee")]);
        var film = new MovieRow("m01", "Example", 2024, 6000, "Sweden", "Drama", "Swedish", 1, "SEK", "Example");
        var error = Assert.Throws<InvalidDataException>(() =>
            new MovieCatalog(people, [film], [], [new MovieCastRow(movieKey, personKey)]));

        Assert.Contains("MovieCast.txt", error.Message);
        Assert.Contains(column, error.Message);
        Assert.Contains("missing", error.Message);
    }

    [Fact]
    public void MovieCastAndReviewsReuseTheSamePeople()
    {
        var fixtures = new MovieFixtures();
        var first = fixtures.CreateMovie(movieKey: "m01", reviewCount: 1);
        var second = fixtures.CreateMovie(movieKey: "m04");
        var actor = Assert.Single(first.Actors.Intersect(second.Actors));
        Assert.Same(actor.Person, Assert.Single(first.Reviews).Reviewer);
    }
}
