using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using Xunit;

namespace MovieAPI.Tests.Repositories;

public class RepositoryQueryTests
{
    [Theory]
    [Trait("Priority", "Normal")]
    [InlineData("movie-filters")]
    [InlineData("movie-cast")]
    [InlineData("movie-details")]
    [InlineData("actor-birth-year")]
    [InlineData("actor-movie-title")]
    [InlineData("actor-movie-id")]
    [InlineData("actor-by-id")]
    [InlineData("person-by-id")]
    [InlineData("persons")]
    [InlineData("genres")]
    [InlineData("genre-by-id")]
    [InlineData("genre-by-name")]
    [InlineData("genre-by-movie")]
    [InlineData("genres-without-movies")]
    [InlineData("reviews")]
    [InlineData("reviews-by-movie")]
    [InlineData("review-by-id")]
    [InlineData("report-top-five")]
    [InlineData("report-averages")]
    [InlineData("report-active-actors")]
    [InlineData("report-longest")]
    [InlineData("report-most-reviews")]
    [InlineData("report-popular-genres")]
    public async Task QueriesCompileBeforeAnyDatabaseConnection(string query)
    {
        // EF translates the query before opening its connection. Opening is always blocked here.
        var options = new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer("Server=localhost;Database=QueryCompilationChecks;Integrated Security=true;TrustServerCertificate=true")
            .AddInterceptors(new BlockDatabaseConnection())
            .Options;
        await using var context = new MovieContext(options);
        IMovieRepository movies = new MovieRepository(context);
        IActorRepository actors = new ActorRepository(context);
        IPersonRepository persons = new PersonRepository(context);
        IGenreRepository genres = new GenreRepository(context);
        IReviewRepository reviews = new ReviewRepository(context);
        IReportRepository reports = new ReportRepository(context);

        var paging = new PagingParameters();
        Func<Task> execute = query switch
        {
            "movie-filters" => () => movies.GetFilteredAsync("Drama", 2020, "Alex Rivera", null, paging),
            "movie-cast" => () => movies.GetWithActorsAsync(7),
            "movie-details" => () => movies.GetDetailsAsync(7),
            "actor-birth-year" => () => actors.GetActorsByBirthYearAsync(1990, paging),
            "actor-movie-title" => () => actors.GetActorsByMovieTitleAsync("Example", paging),
            "actor-movie-id" => () => actors.GetActorsByMovieIdAsync(7, paging),
            "actor-by-id" => () => actors.GetActorAsync(3),
            "person-by-id" => () => persons.GetPersonAsync(3),
            "persons" => () => persons.GetAllPersonsAsync(paging),
            "genres" => () => genres.GetAllGenresAsync(paging),
            "genre-by-id" => () => genres.GetGenreAsync(3),
            "genre-by-name" => () => genres.GetGenreByNameAsync("Drama"),
            "genre-by-movie" => () => genres.GetGenreByMovieIdAsync(7),
            "genres-without-movies" => () => genres.GetGenresWithoutMoviesAsync(paging),
            "reviews" => () => reviews.GetReviewsAsync(paging),
            "reviews-by-movie" => () => reviews.GetReviewsAsync(paging, 7),
            "review-by-id" => () => reviews.GetReviewAsync(3),
            "report-top-five" => () => reports.GetTopFivePerGenreAsync(paging),
            "report-averages" => () => reports.GetAverageRatingsAsync(paging),
            "report-active-actors" => () => reports.GetMostActiveActorsAsync(paging),
            "report-longest" => () => reports.GetLongestPerCountryAsync(paging),
            "report-most-reviews" => () => reports.GetMovieWithMostReviewsAsync(),
            "report-popular-genres" => () => reports.GetPopularGenresAsync(paging),
            _ => throw new ArgumentOutOfRangeException(nameof(query))
        };

        await Assert.ThrowsAsync<ConnectionBlockedException>(execute);
    }

    [Fact]
    [Trait("Priority", "Critical")]
    public void ActorCreationStagesBothTablesWithDatabaseGeneratedIds()
    {
        var options = new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer("Server=localhost;Database=NotOpened;Integrated Security=true;TrustServerCertificate=true")
            .AddInterceptors(new BlockDatabaseConnection()).Options;
        using var context = new MovieContext(options);
        var repository = new ActorRepository(context);

        repository.StageInsert(new ActorCreateDTO
        {
            Name = "Alex", LastName = "Rivera", StageName = "Alex Rivers", BirthDate = null
        });

        var actor = Assert.Single(context.ChangeTracker.Entries<Actor>());
        var person = Assert.Single(context.ChangeTracker.Entries<Person>());
        Assert.Equal(EntityState.Added, actor.State);
        Assert.Equal(EntityState.Added, person.State);
        Assert.True(actor.Property(nameof(Actor.Id)).IsTemporary);
        Assert.True(person.Property(nameof(Person.Id)).IsTemporary);
        Assert.Same(person.Entity, actor.Entity.Person);
        Assert.Equal("Alex Rivers", actor.Entity.StageName);
        Assert.Equal(("Alex", "Rivera", default(DateTime)),
            (person.Entity.Name, person.Entity.LastName, person.Entity.BirthDate));
        Assert.Equal(2, context.ChangeTracker.Entries().Count());
        Assert.Equal("vw_Actor", context.Model.FindEntityType(typeof(ActorDTO))!.GetViewName());
        Assert.Null(context.Model.FindEntityType(typeof(ActorDTO))!.FindPrimaryKey());
    }

    [Fact]
    [Trait("Priority", "Critical")]
    public async Task RepositoryCreationResultsUseGeneratedIdsAndPreserveReviewerIdentity()
    {
        var options = new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer("Server=localhost;Database=NotOpened;Integrated Security=true;TrustServerCertificate=true")
            .AddInterceptors(new BlockDatabaseConnection()).Options;
        using var context = new MovieContext(options);
        var reviewer = new Person { Id = 3, Name = "Alex", LastName = "Rivera" };
        context.Attach(reviewer);

        var genreResult = new GenreRepository(context).StageInsert(new GenreCreateDTO { Name = "  Drama  " });
        var reviewResult = await new ReviewRepository(context).StageInsertAsync(7,
            new ReviewCreateDTO { ReviewerId = 3, Rating = 5, Comment = "Enjoyed it" });

        var genre = Assert.Single(context.ChangeTracker.Entries<Genre>()).Entity;
        var review = Assert.Single(context.ChangeTracker.Entries<Review>()).Entity;
        Assert.Equal(7, review.MovieId);
        Assert.Same(reviewer, review.Reviewer);
        Assert.Equal(EntityState.Unchanged, context.Entry(reviewer).State);
        Assert.Equal(2, context.ChangeTracker.Entries().Count(entry => entry.State == EntityState.Added));

        // Simulate the generated keys becoming available when the interceptor saves.
        genre.Id = 12;
        review.Id = 42;
        Assert.Equal((12, "Drama"), (genreResult().Id, genreResult().Name));
        var result = reviewResult();
        Assert.Equal((42, "Alex Rivera", 5, "Enjoyed it"),
            (result.Id, result.ReviewerName, result.Rating, result.Comment));
    }

    private sealed class ConnectionBlockedException : Exception;

    private sealed class BlockDatabaseConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            throw new ConnectionBlockedException();
        }
    }
}
