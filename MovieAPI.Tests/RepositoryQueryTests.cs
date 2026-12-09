using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using Xunit;

namespace MovieAPI.Tests;

public class RepositoryQueryTests
{
    [Theory]
    [InlineData("movie-filters")]
    [InlineData("movie-cast")]
    [InlineData("movie-details")]
    [InlineData("actor-birth-year")]
    [InlineData("actor-movie-title")]
    [InlineData("persons")]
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

        Func<Task> execute = query switch
        {
            "movie-filters" => () => movies.GetFilteredAsync("Drama", 2020, "Alex Rivera"),
            "movie-cast" => () => movies.GetWithActorsAsync(7),
            "movie-details" => () => movies.GetDetailsAsync(7),
            "actor-birth-year" => () => actors.GetActorsByBirthYearAsync(1990),
            "actor-movie-title" => () => actors.GetActorsByMovieTitleAsync("Example"),
            "persons" => () => persons.GetAllPersonsAsync(),
            _ => throw new ArgumentOutOfRangeException(nameof(query))
        };

        await Assert.ThrowsAsync<ConnectionBlockedException>(execute);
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
