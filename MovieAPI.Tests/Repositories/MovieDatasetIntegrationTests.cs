using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Data;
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
    public async Task PosterFollowsMovieThroughRenameInSummaryAndDetails()
    {
        var movie = await CreateMovieAsync(movieKey: "m01", reviewCount: 1);
        const string path = "posters/midnight-ferry.png";
        await using var transaction = await Db.Database.BeginTransactionAsync();
        await Db.MovieMetadata.Where(m => m.Id == movie.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.PosterPath, path));
        await Db.MovieMetadata.Where(m => m.Id == movie.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.Title, "Ferry at Midnight"));

        var repository = TestPersistence.Movies(Db);
        var page = await repository.GetFilteredAsync(null, null, null, null, new PagingParameters(),
            withActors: false, withReviews: false, withDetails: false, search: "at Mid");
        Assert.Equal(path, Assert.Single(page.Items).PosterPath);
        Assert.Equal(path, (await repository.GetDetailsAsync(movie.Id))!.PosterPath);
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task MoviePageBatchesRequestedCollectionsAndSkipsUnrequestedQueries()
    {
        var movies = await CreateMoviesAsync("MixedGenres");
        var commands = new List<string>();
        var options = new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(Db.Database.GetConnectionString())
            .LogTo(commands.Add, [RelationalEventId.CommandExecuted])
            .Options;
        await using var readDb = new MovieContext(options);
        var repository = TestPersistence.Movies(readDb);
        var paging = new PagingParameters { PageSize = 2 };

        var page = await repository.GetFilteredAsync(null, null, null, null, paging);
        Assert.Equal(4, commands.Count); // Count, page, cast and active reviews.
        Assert.Equal(movies.Count, page.TotalItems);
        Assert.Equal(2, page.Items.Count);
        foreach (var item in page.Items)
        {
            var source = movies.Single(m => m.Id == item.Id);
            Assert.Equal(source.Actors.Select(a => a.Id).Order(), item.Actors.Select(a => a.Id));
            Assert.Equal(source.Reviews.Select(r => r.Id).Order(), item.Reviews.Select(r => r.Id));
        }

        commands.Clear();
        var small = await repository.GetFilteredAsync(null, null, null, null, paging,
            withActors: false, withReviews: false, withDetails: false);
        Assert.Equal(2, commands.Count);
        Assert.Equal(page.Items.Select(m => m.Id), small.Items.Select(m => m.Id));
        Assert.All(small.Items, movie =>
        {
            Assert.Null(movie.Synopsis);
            Assert.Empty(movie.Actors);
            Assert.Empty(movie.Reviews);
        });

        commands.Clear();
        paging.Page = 10;
        var empty = await repository.GetFilteredAsync(null, null, null, null, paging);
        Assert.Empty(empty.Items);
        Assert.Equal(movies.Count, empty.TotalItems);
        Assert.Single(commands);
    }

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
