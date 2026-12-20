using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Core.Snapshots;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using MovieAPI.Services.BusinessRules;
using MovieAPI.Services.Validation;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("TestType", "Unit of work")]
[Trait("Category", "Integration")]
public class MovieSnapshotIntegrationTests : DatabaseFixture
{
    [Fact]
    public async Task NewGraphKeepsItsTemporaryLinksAfterSqlAssignsKeysAndTrackingEnds()
    {
        await using var request = CreateContext();
        var rules = new StreamingRules(new SnapshotReads());
        var work = new UnitOfWork(request, new ValidationService(), rules);
        var movie = new MovieFixtures().CreateMovie(reviewCount: 1, movieKey: "m03");
        var entry = request.Add(movie);
        var movieKey = entry.Property(m => m.Id).CurrentValue;
        var actorKey = request.Entry(movie.Actors.Single()).Property(a => a.Id).CurrentValue;
        var genreKey = request.Entry(movie.Genre).Property(g => g.Id).CurrentValue;
        var budgetKey = request.Entry(movie.Details!.Budget).Property(b => b.Id).CurrentValue;
        Assert.True(entry.Property(m => m.Id).IsTemporary);

        await work.SaveChangesAsync();
        request.ChangeTracker.Clear();
        var changes = rules.LastFrontier!;
        Assert.NotEqual(movieKey, movie.Id);
        Assert.Equal(movieKey, Assert.Single(changes.Added.For<MovieMetadata>()));
        Assert.Contains(new FieldWrite(typeof(MovieMetadata), movieKey, nameof(MovieMetadata.Title), false),
            changes.WrittenFields);
        Assert.Equal(new Credit(movieKey, actorKey), Assert.Single(changes.AddedCredits));
        Assert.Equal(new GenreEdit(movieKey, genreKey), Assert.Single(changes.Genres));
        Assert.Equal(movieKey, Assert.Single(changes.Reviews).MovieId);
        var link = Assert.Single(changes.Details);
        Assert.Equal(movieKey, link.MovieId);
        Assert.Equal(budgetKey, link.BudgetId);
        Assert.Equal(budgetKey, Assert.Single(changes.Budgets).BudgetId);
        Assert.Empty(changes.References);
        Assert.Equal(movie.Id, await Db.Review.Select(r => r.MovieId).SingleAsync());
    }

    [Fact]
    public async Task DetachedPartialEditIgnoresUnwrittenValuesAndUnchangedTrackedRows()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var rules = new StreamingRules(new SnapshotReads());
        var work = new UnitOfWork(request, new ValidationService(), rules);
        request.AttachRange(Enumerable.Range(1, 512).Select(i => new Genre { Id = i, Name = "Unchanged" }));
        var stub = new MovieMetadata { Id = movie.Id, Title = " ", GenreId = int.MaxValue, Duration = 600 };
        request.Attach(stub).Property(m => m.Duration).IsModified = true;

        await work.SaveChangesAsync();

        var changes = rules.LastFrontier!;
        Assert.Equal(600, Assert.Single(changes.Durations));
        Assert.Equal(new FieldWrite(typeof(MovieMetadata), movie.Id, nameof(MovieMetadata.Duration), false),
            Assert.Single(changes.WrittenFields));
        Assert.Empty(changes.RequiredTexts);
        Assert.Empty(changes.TextLengths);
        Assert.Empty(changes.Titles);
        Assert.Empty(changes.Genres);
        Assert.Empty(changes.RenamedGenres);
        Assert.Empty(changes.References);
        Assert.Empty(changes.ReleaseYears);
        var saved = await Db.MovieMetadata.AsNoTracking().SingleAsync();
        Assert.Equal((movie.Title, movie.GenreId, 600), (saved.Title, saved.GenreId, saved.Duration));
    }

    [Fact]
    public async Task EachSaveCapturesOnlyTheEditedValuesAndNeverRetainsLiveEntities()
    {
        await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var rules = new StreamingRules(new SnapshotReads());
        var work = new UnitOfWork(request, new ValidationService(), rules);
        var movie = await request.MovieMetadata.Include(m => m.Details).ThenInclude(d => d!.Budget).SingleAsync();
        movie.Title = "First edit";
        await work.SaveChangesAsync();
        var first = rules.LastFrontier!;

        movie.Title = "Second edit";
        movie.Details!.Budget.Amount = 42m;
        await work.SaveChangesAsync();
        var second = rules.LastFrontier!;

        Assert.Equal(new TitleEdit(movie.Id, "First edit"), Assert.Single(first.Titles));
        Assert.Empty(first.Budgets);
        Assert.Empty(first.References);
        Assert.Empty(first.Genres);
        Assert.Empty(first.ReleaseYears);
        Assert.Equal(new TitleEdit(movie.Id, "Second edit"), Assert.Single(second.Titles));
        Assert.Equal(new BudgetEdit(movie.Details.BudgetId, 42m, null), Assert.Single(second.Budgets));
        Assert.Empty(second.Details);
        Assert.Empty(second.References);
    }

    [Fact]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T14")]
    public async Task RejectedWriteClearsTrackedStateAndTheSameContextCanSaveACorrection()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var writes = 0;
        request.SavedChanges += (_, _) => writes++;
        (await request.Set<Budget>().SingleAsync()).Amount = 1_000_001m;
        work.Genres.StageInsert("Rejected");

        await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);

        Assert.Equal(1, writes);
        Assert.Empty(request.ChangeTracker.Entries());
        Assert.False(await request.Genre.AnyAsync(g => g.Name == "Rejected"));
        var budget = await request.Set<Budget>().SingleAsync();
        Assert.Equal(movie.Details!.Budget.Amount, budget.Amount);
        budget.Amount = 900_000m;
        await work.SaveChangesAsync();
        Assert.Equal(900_000m, await Db.Set<Budget>().Select(b => b.Amount).SingleAsync());
    }

    [Theory]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T15")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallerCannotCommitRejectedRowsEvenIfItCatchesTheError(bool mars)
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        var connection = new SqlConnectionStringBuilder(Db.Database.GetConnectionString())
        {
            MultipleActiveResultSets = mars
        };
        await using var request = new MovieContext(new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(connection.ConnectionString).Options);
        var work = TestPersistence.Work(request);
        await using var transaction = await request.Database.BeginTransactionAsync();
        work.Genres.StageInsert("Earlier");
        await work.SaveChangesAsync();
        work.Genres.StageInsert("Rejected");
        (await request.Set<Budget>().SingleAsync()).Amount = 1_000_001m;

        await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);
        Assert.Empty(request.ChangeTracker.Entries());
        Assert.Null(request.Database.CurrentTransaction);
        Assert.False(await Db.Genre.AnyAsync(g => g.Name == "Earlier"));
        Assert.False(await Db.Genre.AnyAsync(g => g.Name == "Rejected"));
        Assert.Equal(movie.Details!.Budget.Amount, await Db.Set<Budget>().Select(b => b.Amount).SingleAsync());
    }

    [Fact]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T09")]
    public async Task CatalogCheckFiltersInSqlAndCollapsesRepeatedErrorsWithoutTrackingMovies()
    {
        var movie = await CreateMovieAsync(movieKey: "m02");
        await Db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.Genre SET Name = 'dOCUMENtary' WHERE Id = {movie.GenreId};
            INSERT dbo.MovieMetadata (Title, [Year], Duration, GenreId)
            SELECT TOP (1024) CONCAT('Film ', ROW_NUMBER() OVER (ORDER BY (SELECT NULL))), 2024, 600, {movie.GenreId}
            FROM sys.all_objects a CROSS JOIN sys.all_objects b;

            INSERT dbo.MovieActor (MovieId, ActorId)
            SELECT m.Id, a.ActorId FROM dbo.MovieMetadata m
            CROSS JOIN (SELECT ActorId FROM dbo.MovieActor WHERE MovieId = {movie.Id}) a
            WHERE m.Id <> {movie.Id};
            """);
        // Even a cast larger than both thresholds must stay in SQL for other genres.
        await CreateMovieAsync(movieKey: "m07");
        var reads = new SnapshotReads();
        await using var request = new MovieContext(new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(Db.Database.GetConnectionString()).AddInterceptors(reads).Options);
        var rules = new StreamingRules(reads);
        var work = new UnitOfWork(request, new ValidationService(), rules);
        var settings = request.Attach(new BusinessRuleSettings { Id = 1 });
        // The mixed SQL projection must exclude rows exactly at both inclusive limits.
        settings.Property(s => s.MaxActorsPerDocumentary).CurrentValue = 2;
        settings.Property(s => s.MaxDocumentaryBudget).CurrentValue = 1_000_000m;
        await work.SaveChangesAsync();
        Assert.Single(request.ChangeTracker.Entries());
        Assert.Equal(0, Assert.Single(reads.Rows));

        settings.Property(s => s.MaxActorsPerDocumentary).CurrentValue = 1;
        settings.Property(s => s.MaxDocumentaryBudget).CurrentValue = 999_999.9999m;
        var error = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Equal([0, 1025], reads.Rows);
        Assert.Equal(1025, rules.CheckedWhileReading);
        Assert.Equal(2, error.Errors!.Count);
        Assert.Equal(ErrorMessages.DocumentaryActorLimitReached(1), Assert.Single(error.Errors["Actors"]));
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("SEK", 999_999.9999m),
            Assert.Single(error.Errors["BudgetAmount"]));
        Assert.Empty(request.ChangeTracker.Entries());
        var saved = await work.GetBusinessRuleSettingsAsync();
        Assert.Equal(2, saved.MaxActorsPerDocumentary);
        Assert.Equal(1_000_000m, saved.MaxDocumentaryBudget);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task SqlAndInMemoryLimitsSelectTheSameMovies(bool checkCast, bool checkBudget)
    {
        var castOnly = await CreateMovieAsync(movieKey: "m08");
        var budgetOnly = await CreateMovieAsync(movieKey: "m02");
        var below = await CreateMovieAsync(movieKey: "m03");
        var drama = await CreateMovieAsync(movieKey: "m07");
        var leadingSpace = await CreateMovieAsync(movieKey: "m01");
        var differentWidth = await CreateMovieAsync(movieKey: "m06");
        castOnly.Genre.Name = "dOCUMENtary";
        budgetOnly.Details!.Budget.Amount = 350_000.0001m;
        // SQL treats trailing spaces as equal for the unique name index.
        leadingSpace.Genre = new Genre { Name = " Documentary" };
        leadingSpace.Actors.Add(castOnly.Actors.Last());
        differentWidth.Genre = new Genre { Name = "\uFF24ocumentary" }; // Full-width D
        await Db.SaveChangesAsync();

        var reads = new SnapshotReads();
        await using var request = new MovieContext(new DbContextOptionsBuilder<MovieContext>()
            .UseSqlServer(Db.Database.GetConnectionString()).AddInterceptors(reads).Options);
        var selected = new List<int>();
        var work = new UnitOfWork(request, new ValidationService(), new StreamingRules(reads, selected.Add));
        var settings = await request.Set<BusinessRuleSettings>().SingleAsync();
        if (checkCast) request.Entry(settings).Property(s => s.MaxActorsPerDocumentary).CurrentValue = 2;
        if (checkBudget) request.Entry(settings).Property(s => s.MaxDocumentaryBudget).CurrentValue = 350_000m;

        // Use the ordinary in-memory validators, including their string comparison and inclusive limits.
        MovieMetadata[] movies = [castOnly, budgetOnly, below, drama, leadingSpace, differentWidth];
        var expected = movies.Where(m =>
            (checkCast && settings.ValidateCast(m.Genre.Name, m.Actors.Count, false, true) != null) ||
            (checkBudget && settings.ValidateGenreBudget(m.Genre.Name, m.Details!.Budget.Amount,
                m.Details.Budget.Currency.Name, true) != null)).Select(m => m.Id).ToArray();
        Assert.Equal(checkCast, expected.Contains(castOnly.Id));
        Assert.Equal(checkBudget, expected.Contains(budgetOnly.Id));
        Assert.DoesNotContain(below.Id, expected);
        Assert.DoesNotContain(drama.Id, expected);
        Assert.DoesNotContain(leadingSpace.Id, expected);
        Assert.DoesNotContain(differentWidth.Id, expected);

        await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Equal(expected.Order(), selected.Order());
        Assert.Equal(expected.Length, Assert.Single(reads.Rows));
        Assert.Empty(request.ChangeTracker.Entries());
    }

    // A buffered ToListAsync would close the reader before the first validation call.
    private sealed class StreamingRules(SnapshotReads reads, Action<int>? observeCandidate = null) : IBusinessRuleValidator
    {
        private readonly BusinessRuleValidator rules = new();
        public int CheckedWhileReading { get; private set; }

        public ChangeFrontier? LastFrontier { get; private set; }

        public ValidationPlan PlanValidation(ChangeFrontier changes)
        {
            LastFrontier = changes;
            return rules.PlanValidation(changes);
        }

        public ValidationError? ValidateCast(BusinessRuleSettings settings, MovieLimitSnapshot movie,
            bool castIncreased, bool ruleOrGenreChanged)
        {
            if (reads.ReaderOpen) CheckedWhileReading++;
            observeCandidate?.Invoke(movie.MovieId);
            return rules.ValidateCast(settings, movie, castIncreased, ruleOrGenreChanged);
        }

        public ValidationError? ValidateBudget(BusinessRuleSettings settings, MovieLimitSnapshot movie,
            bool ruleOrLookupChanged)
        {
            if (!movie.CastSize.HasValue) observeCandidate?.Invoke(movie.MovieId);
            return rules.ValidateBudget(settings, movie, ruleOrLookupChanged);
        }
        public ValidationError MissingReference(ReferenceEdit reference) => rules.MissingReference(reference);
        public ValidationError? ValidateViewingCountry(string? code) => rules.ValidateViewingCountry(code);
        public IEnumerable<ValidationError> ValidateRelationships(RelationshipPlan changes, RelationshipFacts stored) =>
            rules.ValidateRelationships(changes, stored);
        public ValidationError? ValidateMinimumBudget(decimal minimum, decimal amount) =>
            rules.ValidateMinimumBudget(minimum, amount);
        public ReviewRefreshPlan PlanReviewRefresh(ValidationPlan plan, IEnumerable<ReviewChangeSnapshot> reviews) =>
            rules.PlanReviewRefresh(plan, reviews);
        public ReviewSchedule GetReviewSchedule(BusinessRuleSettings settings, bool scheduled) =>
            rules.GetReviewSchedule(settings, scheduled);
        public int GetReviewLimit(BusinessRuleSettings settings, int releaseYear, int currentYear) =>
            rules.GetReviewLimit(settings, releaseYear, currentYear);
        public ConflictError? ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives) =>
            rules.ValidateRefresh(plan, moviesWithNewArchives);
    }

    private sealed class SnapshotReads : DbCommandInterceptor
    {
        public List<int> Rows { get; } = [];
        public bool ReaderOpen { get; private set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("Movie limit snapshots")) ReaderOpen = true;
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult DataReaderDisposing(DbCommand command,
            DataReaderDisposingEventData eventData, InterceptionResult result)
        {
            // Both paths exhaust the reader. Its final ReadAsync returns false.
            if (command.CommandText.Contains("Movie limit snapshots"))
            {
                ReaderOpen = false;
                Rows.Add(eventData.ReadCount - 1);
            }
            return result;
        }
    }
}
