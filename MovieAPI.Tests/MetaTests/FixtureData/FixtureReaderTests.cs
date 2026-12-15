using MovieAPI.Core.Models;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.MetaTests.FixtureData;

[Trait("Priority", "Normal")]
public class FixtureReaderTests
{
    [Fact]
    public void ReadsByHeaderEvenWhenColumnsAreReordered()
    {
        using var file = new StringReader("""
            Comment | RATING | ReviewKey
            "Great cast | slow start" | 4 | r01

            Worth watching | 3 | r02
            """);

        var rows = FixtureReader.Read<ReviewRow>(file, "Reviews.txt");

        Assert.Equal(new ReviewRow("r01", Rating.VeryGood, "Great cast | slow start"), rows[0]);
        Assert.Equal(new ReviewRow("r02", Rating.Good, "Worth watching"), rows[1]);
    }

    [Fact]
    public void ReviewsShareThePersonWithTheMatchingKeyRegardlessOfRowOrder()
    {
        using var file = new StringReader("""
            LastName | PersonKey | Name
            Lee      | p02       | Sam
            Vega     | p01       | Inés
            """);
        var fixtures = new MovieFixtures(FixtureReader.Read<PersonRow>(file, "Persons.txt"),
        [
            new ReviewRow("r02", Rating.Excellent, "Second"),
            new ReviewRow("r01", Rating.Good, "First")
        ], [new ReviewPair("Default", "r02", "p01"), new ReviewPair("Default", "r01", "p01")]);
        var first = Assert.Single(fixtures.CreateMovie(reviewCount: 1).Reviews);
        var second = fixtures.CreateReview("r02");

        Assert.Equal("First", first.Comment);
        Assert.Equal("Second", second.Comment);
        Assert.Equal("Inés", first.Reviewer.Name);
        Assert.Equal("Vega", first.Reviewer.LastName);
        Assert.Same(first.Reviewer, second.Reviewer);
        Assert.NotSame(first, second);

        var reassigned = fixtures.CreateReview("r02", "p02");
        Assert.Equal("Sam", reassigned.Reviewer.Name);
        Assert.Equal(second.Comment, reassigned.Comment);
        Assert.Equal(second.Rating, reassigned.Rating);
        Assert.Same(first.Reviewer, fixtures.CreateReview("r02").Reviewer);
    }

    [Fact]
    public void BulkSetupUsesOnlyPairsAndCanReuseReviewTextAcrossPeople()
    {
        var fixtures = new MovieFixtures(
            [new PersonRow("p01", "Inés", "Vega"), new PersonRow("p02", "Sam", "Lee")],
            [new ReviewRow("r01", Rating.Good, "Unused"), new ReviewRow("r02", Rating.Fair, "Shared")],
            [new ReviewPair("Default", "r02", "p02"), new ReviewPair("Default", "r02", "p01")]);

        var reviews = fixtures.CreateMovie(reviewCount: 2).Reviews;

        Assert.All(reviews, review => Assert.Equal("Shared", review.Comment));
        Assert.Equal(new[] { "Inés", "Sam" }, reviews.Select(review => review.Reviewer.Name));
        Assert.Equal("Unused", fixtures.CreateReview("r01", "p02").Comment);
        Assert.Throws<InvalidDataException>(() => fixtures.CreateReview("r02"));
        Assert.Throws<InvalidDataException>(() => fixtures.CreateReview("r01"));
    }

    [Fact]
    public void DatasetSelectionHappensBeforeCountingAndReviewerLookup()
    {
        var fixtures = new MovieFixtures(
            [new PersonRow("p01", "Hana", "Ito"), new PersonRow("p02", "Alex", "Rivera")],
            [new ReviewRow("r01", Rating.Good, "First"), new ReviewRow("r02", Rating.Fair, "Second")],
            [
                new ReviewPair("Default", "r01", "p01"),
                new ReviewPair("Other", "r02", "p02"),
                new ReviewPair("Default", "r02", "p01")
            ]);

        var review = Assert.Single(fixtures.CreateMovie(dataset: "other", reviewCount: 1).Reviews);
        Assert.Equal("Second", review.Comment);
        Assert.Equal("Alex", review.Reviewer.Name);
        Assert.Same(review.Reviewer, fixtures.CreateReview("r02", dataset: "Other").Reviewer);
        Assert.Equal("Hana", fixtures.CreateReview("r02").Reviewer.Name);
        Assert.Throws<ArgumentOutOfRangeException>(() => fixtures.CreateMovie("Other", reviewCount: 2));
        Assert.Throws<InvalidDataException>(() => fixtures.CreateMovie("Missing"));
    }

    [Fact]
    public void UnnamedPairIsRejected()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            new MovieFixtures([], [], [new ReviewPair(" ", "r01", "p01")]));
        Assert.Contains("Dataset", error.Message);
    }

    [Fact]
    public void DuplicatePersonKeysAreRejected()
    {
        var error = Assert.Throws<InvalidDataException>(() => PersonRow.Index(
            [new PersonRow("p01", "Inés", "Vega"), new PersonRow("P01", "Sam", "Lee")]));

        Assert.Contains("Persons.txt", error.Message);
        Assert.Contains("P01", error.Message);
    }

    [Theory]
    [InlineData("r01", "p99", "Persons.txt", "p99")]
    [InlineData("r99", "p01", "Reviews.txt", "r99")]
    public void MissingPairReferenceReportsBothFilesAndTheKey(string review, string person, string file, string key)
    {
        var error = Assert.Throws<InvalidDataException>(() => new MovieFixtures(
            [new PersonRow("p01", "Sam", "Lee")], [new ReviewRow("r01", Rating.Good, "Example")],
            [new ReviewPair("Default", review, person)]));

        Assert.Contains("ReviewPairs.txt", error.Message);
        Assert.Contains(file, error.Message);
        Assert.Contains(key, error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("R01")]
    public void EmptyAndDuplicateReviewKeysAreRejected(string key)
    {
        var person = new PersonRow("p01", "Sam", "Lee");
        var review = new ReviewRow("r01", Rating.Good, "First");
        var error = Assert.Throws<InvalidDataException>(() =>
            new MovieFixtures([person], [review, review with { ReviewKey = key }], []));

        Assert.Contains("Reviews.txt", error.Message);
        Assert.Contains("ReviewKey", error.Message);
    }

    [Theory]
    [InlineData("ReviewKey|Rating|ReviewKey", "duplicate column 'ReviewKey'")]
    [InlineData("ReviewKey|Comment", "Missing column 'Rating'")]
    [InlineData("ReviewKey|Rating|Commet", "Unknown column 'Commet'")]
    [InlineData("ReviewKey|Rating|Comment\nr01|4", "line 2 expected 3 values")]
    [InlineData("ReviewKey|Rating|Comment\nr01|oops|Good", "line 2 has invalid Rating")]
    [InlineData("ReviewKey|Rating|Comment\nr01|4|\"Unclosed", "line 2 has malformed quoting")]
    public void ReportsWhichFileAndFieldNeedAttention(string text, string expected)
    {
        using var file = new StringReader(text);
        var error = Assert.Throws<InvalidDataException>(() => FixtureReader.Read<ReviewRow>(file, "Reviews.txt"));

        Assert.Contains("Reviews.txt", error.Message);
        Assert.Contains(expected, error.Message);
    }
}
