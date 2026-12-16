using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Data.Repositories;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Repositories;

[Trait("Priority", "High")]
[Trait("Category", "Integration")]
public class ReportCalculationTests : DatabaseFixture
{
    [Fact]
    public async Task MovieAndGenreAveragesIncludeMoreThanOneHundredRatingsRegardlessOfPageSize()
    {
        var movie = await CreateMovieAsync(reviewCount: 1);
        var first = movie.Reviews.Single();
        first.Rating = Rating.Poor;
        for (var i = 0; i < 100; i++)
            movie.Reviews.Add(new Review { ReviewerId = first.ReviewerId, Rating = Rating.Excellent });

        var work = TestPersistence.Work(Db);
        await work.SaveChangesAsync();

        // Dropping any one of these 101 ratings changes the mean.
        const double expected = (1 + 100 * 5) / 101d;
        foreach (var size in new[] { 1, 100 })
        {
            var paging = new PagingParameters { PageSize = size };
            var film = Assert.Single((await work.Reports.GetTopFivePerGenreAsync(paging)).Items);
            Assert.Equal(10, film.Movie.Reviews.Count);
            Assert.Equal(101, film.ReviewCount);
            Assert.Equal(expected, film.AverageRating);

            var genre = Assert.Single((await work.Reports.GetAverageRatingsAsync(paging)).Items);
            Assert.Equal(101, genre.ReviewCount);
            Assert.Equal(expected, genre.AverageRating);
        }
    }

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestType", "Report query")]
    [Trait("TestCase", "BR-003-T28")]
    public async Task GenreAverageWeightsEachReviewEquallyUntilItIsDeleted()
    {
        // The example in the Swagger guide gives the two films different numbers of ratings.
        var first = await CreateMovieAsync(reviewCount: 1);
        var second = await CreateMovieAsync(reviewCount: 3);
        first.Reviews.Single().Rating = Rating.Excellent;
        foreach (var review in second.Reviews) review.Rating = Rating.Poor;
        var empty = new Genre { Name = "Unrated" };
        Db.Genre.Add(empty);
        await Db.SaveChangesAsync();

        var work = TestPersistence.Work(Db);
        var page = await work.Reports.GetAverageRatingsAsync(new PagingParameters());
        var genre = Assert.Single(page.Items, row => row.Genre.Id == first.GenreId);
        Assert.Equal(2, genre.MovieCount);
        Assert.Equal(4, genre.ReviewCount);
        Assert.Equal(2d, genre.AverageRating);
        Assert.Null(Assert.Single(page.Items, row => row.Genre.Id == empty.Id).AverageRating);

        await Db.Database.ExecuteSqlRawAsync(
            "UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 2, MaxReviewsPerOlderMovie = 2 WHERE Id = 1");
        await work.RefreshActiveReviewsAsync();
        var most = await work.Reports.GetMovieWithMostReviewsAsync();
        Assert.NotNull(most);
        Assert.Equal(3, most.ReviewCount);
        Assert.Equal(2, most.Movie.Reviews.Count);
        page = await work.Reports.GetAverageRatingsAsync(new PagingParameters());
        genre = Assert.Single(page.Items, row => row.Genre.Id == first.GenreId);
        Assert.Equal(4, genre.ReviewCount);
        Assert.Equal(2d, genre.AverageRating);

        var archivedId = await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).SingleAsync();
        Assert.True(await work.Reviews.StageDeleteAsync(archivedId));
        await work.SaveChangesAsync();
        page = await work.Reports.GetAverageRatingsAsync(new PagingParameters());
        genre = Assert.Single(page.Items, row => row.Genre.Id == first.GenreId);
        Assert.Equal(3, genre.ReviewCount);
        Assert.Equal(7d / 3, genre.AverageRating);
    }
}
