using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using Xunit;

namespace MovieAPI.Tests.Fixtures;

// xUnit creates a new test instance (and therefore a new database) for each test.
public abstract class DatabaseFixture : IAsyncLifetime
{
    // One slot per test database, including migrations and cleanup. Connections within a test share it.
    private static readonly SemaphoreSlim DatabaseSlots = new(initialCount: 2, maxCount: 2);
    private bool ownsDatabaseSlot;

    private readonly DbContextOptions<MovieContext> options = new DbContextOptionsBuilder<MovieContext>()
        .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database=MovieApiTest_{Guid.NewGuid():N};Integrated Security=true;TrustServerCertificate=true;Pooling=false")
        .Options;

    protected MovieContext Db { get; }
    private readonly bool checkBusinessRules;
    private readonly bool verifyFixtureData;
    private FixtureDataChecks? fixtureData;
    private MovieFixtures? fixtures;
    private MovieFixtures Fixtures => fixtures ??= new MovieFixtures();
    protected MovieContext CreateContext() => new(options);

    protected DatabaseFixture()
    {
        checkBusinessRules = GetType().IsDefined(typeof(CriticalAssertsAttribute), inherit: true);
        verifyFixtureData = GetType().IsDefined(typeof(VerifyFixtureDataAttribute), inherit: true);
        Db = CreateContext();
    }

    public async Task InitializeAsync()
    {
        await DatabaseSlots.WaitAsync();
        ownsDatabaseSlot = true;
        try
        {
            await Db.Database.MigrateAsync();
        }
        catch (Exception migrationError)
        {
            // A failed initialization may leave a partially created database.
            await CleanupAsync(migrationError);
            throw;
        }
    }

    private async Task SaveFixtureAsync()
    {
        if (!verifyFixtureData)
        {
            await Db.SaveChangesAsync();
            return;
        }

        // xUnit runs the method attribute after construction and clears it before disposal.
        // Capture the exception on this test's fixture when it first saves its setup data.
        fixtureData ??= new FixtureDataChecks(
            SkipNameForAttribute.PersonKey is { } key ? Fixtures.GetPerson(key) : null);
        var added = Db.ChangeTracker.Entries().Where(entry => entry.State == EntityState.Added).ToArray();
        await Db.SaveChangesAsync();
        fixtureData.Remember(added);
    }

    protected async Task<IReadOnlyList<Person>> CreateReviewersAsync(int count)
    {
        var reviewers = Fixtures.CreateReviewers(count);
        Db.AddRange(reviewers.Where(person => person.Id == 0));
        await SaveFixtureAsync();
        return reviewers;
    }

    protected Task<MovieMetadata> CreateMovieAsync(int reviewCount = 0, string? movieKey = null) =>
        CreateMovieAsync(MovieFixtures.DefaultDataset, reviewCount, movieKey);

    protected async Task<MovieMetadata> CreateMovieAsync(string dataset, int? reviewCount = null,
        string? movieKey = null)
    {
        var movie = Fixtures.CreateMovie(dataset, reviewCount, movieKey);
        Db.MovieMetadata.Add(movie);
        await SaveFixtureAsync();
        fixtureData?.Capture(movie, movieKey, dataset, reviewCount);
        return movie;
    }

    protected async Task<IReadOnlyList<MovieMetadata>> CreateMoviesAsync(string dataset, int? movieCount = null)
    {
        var movies = Fixtures.CreateMovies(dataset, movieCount);
        Db.MovieMetadata.AddRange(movies);
        await SaveFixtureAsync();
        fixtureData?.CaptureDataset(dataset, movies);
        return movies;
    }

    // Prepare the author for a direct SQL insert. The test controls when the review is written.
    protected async Task<Review> PrepareReviewAsync(string reviewKey, string? personKey = null,
        string dataset = MovieFixtures.DefaultDataset)
    {
        var review = Fixtures.CreateReview(reviewKey, personKey, dataset);
        if (review.Reviewer.Id == 0)
        {
            Db.Add(review.Reviewer);
            await SaveFixtureAsync();
        }
        review.ReviewerId = review.Reviewer.Id;
        return review;
    }

    public async Task DisposeAsync()
    {
        if (!ownsDatabaseSlot) return;

        try
        {
            await using var readDb = CreateContext();
            if (checkBusinessRules)
                await BusinessRuleChecks.VerifyAsync(readDb);
            if (fixtureData is not null)
                await fixtureData.VerifyAsync(readDb);
        }
        catch (Exception verificationError)
        {
            await CleanupAsync(verificationError);
            throw;
        }

        await CleanupAsync();
    }

    private async Task CleanupAsync(Exception? earlierError = null)
    {
        try
        {
            await Db.DisposeAsync();
            await using var cleanup = CreateContext();
            await cleanup.Database.EnsureDeletedAsync();
        }
        catch (Exception cleanupError) when (earlierError is not null)
        {
            // A cleanup error must not hide the original SQL or assertion failure.
            throw new AggregateException(earlierError, cleanupError);
        }
        finally
        {
            ownsDatabaseSlot = false;
            DatabaseSlots.Release();
        }
    }
}
