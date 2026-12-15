using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.MetaTests.FixtureData;

[CriticalAsserts]
[Trait("Priority", "Normal")]
[Trait("Category", "Integration")]
public class ReviewFixtureTests : DatabaseFixture
{
    [Fact]
    public async Task NamedDatasetSavesAllItsPairsWithoutAnExplicitCount()
    {
        const string dataset = "MixedRatings";
        var pairs = FixtureReader.Load<ReviewPair>()
            .Where(pair => string.Equals(pair.Dataset, dataset, StringComparison.OrdinalIgnoreCase)).ToList();
        var movie = await CreateMovieAsync(dataset: dataset);
        var saved = await Db.GetReviewsAsync(movie.Id);

        Assert.Equal(pairs.Count, saved.Count);
        foreach (var pair in pairs)
        {
            var expected = await PrepareReviewAsync(pair.ReviewKey, pair.PersonKey);
            Assert.Contains(saved, review => review.ReviewerId == expected.ReviewerId &&
                review.Rating == expected.Rating && review.Comment == expected.Comment);
        }
    }

    [Fact]
    public async Task TenReviewersCanBeCreatedWithoutMoviesOrReviews()
    {
        var reviewers = await CreateReviewersAsync(count: 10);

        Assert.Equal(10, await Db.Set<Person>().CountAsync());
        Assert.Distinct(reviewers.Select(person => person.Id));
        Assert.False(await Db.MovieMetadata.AnyAsync());
        Assert.False(await Db.Review.AnyAsync());

        var review = await PrepareReviewAsync(reviewKey: "r11", personKey: "p01");
        Assert.Same(reviewers[0], review.Reviewer);
        Assert.Equal(reviewers[0].Id, review.ReviewerId);
        Assert.Equal(10, await Db.Set<Person>().CountAsync());
        Assert.False(await Db.Review.AnyAsync());
    }

    [Fact]
    public async Task BatchInsertKeepsEachReviewersRatingAndCommentTogether()
    {
        var movie = await CreateMovieAsync(reviewCount: 0);
        var first = await PrepareReviewAsync(reviewKey: "r08", personKey: "p02");
        var second = await PrepareReviewAsync(reviewKey: "r10", personKey: "p01");

        await Db.InsertTwoReviewsAsync(movie.Id, first, second);

        var saved = await Db.GetReviewsAsync(movie.Id);
        Assert.Equal(2, saved.Count);
        foreach (var expected in new[] { first, second })
        {
            var actual = Assert.Single(saved, r => r.ReviewerId == expected.Reviewer.Id);
            Assert.Equal(expected.Reviewer.Name, actual.Reviewer.Name);
            Assert.Equal(expected.Reviewer.LastName, actual.Reviewer.LastName);
            Assert.Equal(expected.Rating, actual.Rating);
            Assert.Equal(expected.Comment, actual.Comment);
        }
    }
}
