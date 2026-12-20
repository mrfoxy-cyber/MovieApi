using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using MovieAPI.Services;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class ConfiguredLimitIntegrationTests : DatabaseFixture
{
    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T21")]
    public async Task CombinedSettingsChangeUsesOneLimitPerMovie()
    {
        await Db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.BusinessRuleSettings
            SET MaxReviewsPerMovie = 11, MaxReviewsPerOlderMovie = 6, OlderMovieAgeThreshold = 50;
            """);
        var older = await CreateMovieAsync(reviewCount: 10);
        var recent = await CreateMovieAsync(reviewCount: 10);
        older.Year = DateTime.UtcNow.Year - 21;
        recent.Year = DateTime.UtcNow.Year - 20;
        await Db.SaveChangesAsync();

        // Record every write, including intermediate ones, in this disposable database.
        await Db.Database.ExecuteSqlRawAsync("CREATE TABLE dbo.ReviewWrites (ReviewId int NOT NULL);");
        await Db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER dbo.RecordReviewWrites ON dbo.Review AFTER UPDATE AS
            BEGIN
                SET NOCOUNT ON;
                INSERT dbo.ReviewWrites SELECT Id FROM inserted;
            END;
            """);

        var settings = Db.Entry(await Db.Set<BusinessRuleSettings>().SingleAsync());
        settings.Property(s => s.MaxReviewsPerMovie).CurrentValue = 10;
        settings.Property(s => s.MaxReviewsPerOlderMovie).CurrentValue = 5;
        settings.Property(s => s.OlderMovieAgeThreshold).CurrentValue = 20;
        settings.Property(s => s.MinMovieBudget).CurrentValue = 1;
        await TestPersistence.Work(Db).SaveChangesAsync();

        var written = await Db.Database.SqlQueryRaw<int>("SELECT ReviewId AS [Value] FROM dbo.ReviewWrites")
            .OrderBy(id => id).ToListAsync();
        Assert.Equal(older.Reviews.Select(r => r.Id).Order().Take(5), written);
        Assert.Equal(5, await Db.CountReviewsAsync(older.Id));
        Assert.Equal(10, await Db.CountReviewsAsync(recent.Id));
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T07")]
    public async Task CompetingServicesRespectTheConfiguredReviewLimit()
    {
        var movie = await CreateMovieAsync(reviewCount: 2);
        var a = await PrepareReviewAsync("r03");
        var b = await PrepareReviewAsync("r04");
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 3");
        await using var first = CreateContext();
        await using var second = CreateContext();
        await first.Database.OpenConnectionAsync();
        await second.Database.OpenConnectionAsync();
        var reviews = ServiceManager.Create(TestPersistence.Work(first)).Reviews;
        var competing = ServiceManager.Create(TestPersistence.Work(second)).Reviews;

        var results = await Task.WhenAll(
            reviews.CreateReviewAsync(movie.Id, new ReviewCreateDTO { ReviewerId = a.ReviewerId, Rating = 4 }),
            competing.CreateReviewAsync(movie.Id, new ReviewCreateDTO { ReviewerId = b.ReviewerId, Rating = 4 }));

        Assert.All(results, r => Assert.True(r.IsSuccess, r.Message));
        Assert.Equal(3, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(4, await Db.Review.CountAsync());
        Assert.Equal(movie.Reviews.Min(r => r.Id),
            await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).SingleAsync());

        await SetGeneralLimitAsync(Db, 4);
        Assert.Equal(4, await Db.CountReviewsAsync(movie.Id));
        var added = await reviews.CreateReviewAsync(movie.Id, new ReviewCreateDTO { ReviewerId = b.ReviewerId, Rating = 4 });
        Assert.True(added.IsSuccess, added.Message);
        Assert.Equal(4, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(5, await Db.Review.CountAsync());
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T08")]
    public async Task LimitChangeWaitsForUncommittedReviewThenArchivesOldest()
    {
        var movie = await CreateMovieAsync(reviewCount: 2);
        var review = await PrepareReviewAsync("r03");
        await using var other = CreateContext();
        await other.Database.OpenConnectionAsync();
        await using var transaction = await Db.Database.BeginTransactionAsync();
        await Db.InsertReviewAsync(movie.Id, review);
        // The unit of work refreshes the changed limit in the same transaction.
        await other.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 500");
        // EF wraps the SQL lock timeout raised while reading reviews after the settings write.
        var blocked = await Record.ExceptionAsync(() => SetGeneralLimitAsync(other, 2));
        Assert.Equal(1222, Assert.IsType<SqlException>(blocked?.GetBaseException()).Number);
        Assert.Equal(10, (await TestPersistence.Work(other).GetBusinessRuleSettingsAsync()).MaxReviewsPerMovie);
        await transaction.CommitAsync();
        await SetGeneralLimitAsync(other, 2);
        Assert.Equal(2, (await TestPersistence.Work(other).GetBusinessRuleSettingsAsync()).MaxReviewsPerMovie);
        Assert.Equal(2, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(movie.Reviews.Min(r => r.Id),
            await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).SingleAsync());
    }

    [Fact]
    [Trait("TestType", "Service integration")]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T04")]
    public async Task CastLimitAppliesToAssignmentGenreChangesAndRenames()
    {
        var documentary = await CreateMovieAsync(movieKey: "m03");
        var drama = await CreateMovieAsync(movieKey: "m01");
        var actor = drama.Actors.First();
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxActorsPerDocumentary = 1");
        await using var request = CreateContext();
        var services = ServiceManager.Create(TestPersistence.Work(request));
        var result = await services.Actors.AddActorToMovieAsync(documentary.Id, actor.Id);
        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(ErrorMessages.GenreActorLimitReached("Documentary", 1), result.Message);
        var patch = new MoviePatch { GenreId = new(documentary.GenreId) };
        var changed = await services.Movies.PatchMovieAsync(drama.Id, patch);
        Assert.Equal(ServiceError.Validation, changed.Error);
        Assert.Equal(ErrorMessages.DocumentaryActorLimitReached(1), changed.Message);

        // Free the name so this rename reaches the cast check.
        Assert.True((await services.Genres.UpdateGenreAsync(documentary.GenreId, new() { Name = "History" })).IsSuccess);
        var renamed = await services.Genres.UpdateGenreAsync(drama.GenreId, new GenreUpdateDTO { Name = "Documentary" });
        Assert.Equal(ServiceError.Conflict, renamed.Error);
        Assert.Equal(ErrorMessages.DocumentaryActorLimitReached(1), renamed.Message);
        Assert.Equal("Drama", (await services.Genres.GetGenreByIdAsync(drama.GenreId))!.Name);
    }

    [Fact]
    [Trait("TestType", "Service integration")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T04")]
    [Trait("BusinessRule", "BR-008")]
    [Trait("TestCase", "BR-008-T05")]
    public async Task BudgetLimitsUseTheConfiguredInclusiveAmounts()
    {
        var documentary = await CreateMovieAsync(movieKey: "m03");
        var drama = await CreateMovieAsync(movieKey: "m01");
        await Db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = 500.0001, MaxDocumentaryBudget = 320000.0001
            """);
        await using var request = CreateContext();
        var movies = ServiceManager.Create(TestPersistence.Work(request)).Movies;
        Assert.True((await SetBudgetAsync(documentary.Id, 320000.0001m)).IsSuccess);
        Assert.True((await SetBudgetAsync(drama.Id, 500.0001m)).IsSuccess);
        var high = await SetBudgetAsync(documentary.Id, 320000.0002m);
        var low = await SetBudgetAsync(drama.Id, 500m);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("EUR", 320000.0001m), high.Message);
        Assert.Equal(ErrorMessages.BudgetBelowMinimum(500.0001m), low.Message);
        Assert.Equal(320000.0001m, (await movies.GetMovieByIdAsync(documentary.Id))!.BudgetAmount);
        await RejectAsync(51008, () => Db.UpdateBudgetAmountAsync(drama.Details!.BudgetId, 500m));

        Task<ServiceResult<MovieDTO>> SetBudgetAsync(int id, decimal amount)
        {
            var patch = new MoviePatch { BudgetAmount = new(amount) };
            return movies.PatchMovieAsync(id, patch);
        }
    }

    [Fact]
    [Trait("TestType", "Service integration")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T05")]
    public async Task GenreAndBudgetCanChangeTogetherInEitherDirection()
    {
        var movie = await CreateMovieAsync(movieKey: "m04");
        var documentary = await CreateMovieAsync(movieKey: "m03");
        await ChangeAsync(documentary.GenreId, 900000m);
        await ChangeAsync(movie.GenreId, 2300000m);

        async Task ChangeAsync(int genre, decimal amount)
        {
            await using var request = CreateContext();
            var movies = ServiceManager.Create(TestPersistence.Work(request)).Movies;
            var patch = new MoviePatch { GenreId = new(genre), BudgetAmount = new(amount) };
            var result = await movies.PatchMovieAsync(movie.Id, patch);
            Assert.True(result.IsSuccess, result.Message);
            var saved = await movies.GetMovieByIdAsync(movie.Id);
            Assert.Equal(genre, saved!.GenreId);
            Assert.Equal(amount, saved.BudgetAmount);
        }
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T05")]
    public async Task OnlyOneActorGetsTheLastConfiguredPlace()
    {
        var documentary = await CreateMovieAsync(movieKey: "m03");
        var drama = await CreateMovieAsync(movieKey: "m01");
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxActorsPerDocumentary = 2");
        await using var first = CreateContext();
        await using var second = CreateContext();
        await first.Database.OpenConnectionAsync();
        await second.Database.OpenConnectionAsync();
        var results = await Task.WhenAll(
            ServiceManager.Create(TestPersistence.Work(first)).Actors.AddActorToMovieAsync(documentary.Id, drama.Actors.First().Id),
            ServiceManager.Create(TestPersistence.Work(second)).Actors.AddActorToMovieAsync(documentary.Id, drama.Actors.Last().Id));

        Assert.Single(results, r => r.IsSuccess);
        Assert.Single(results, r => r.Error == ServiceError.Conflict);
        var saved = await TestPersistence.Movies(Db).GetWithActorsAsync(documentary.Id);
        Assert.Equal(2, saved!.Actors.Count);
    }

    [Fact]
    [Trait("TestType", "Service integration")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T07")]
    public async Task GenreRenameChecksExistingBudgets()
    {
        var movie = await CreateMovieAsync(movieKey: "m04");
        await using var request = CreateContext();
        var services = ServiceManager.Create(TestPersistence.Work(request));
        var result = await services.Genres.UpdateGenreAsync(movie.GenreId, new GenreUpdateDTO { Name = "Documentary" });

        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("USD", 1000000m), result.Message);
        Assert.Equal(movie.Genre.Name, (await services.Genres.GetGenreByIdAsync(movie.GenreId))!.Name);
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T06")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T06")]
    public async Task DirectSqlCanExceedBothDocumentaryLimits()
    {
        var documentary = await CreateMovieAsync(movieKey: "m02");
        var drama = await CreateMovieAsync(movieKey: "m01");
        // Roll back the deliberately invalid data before the independent fixture audit.
        await using var transaction = await Db.Database.BeginTransactionAsync();
        await Db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.BusinessRuleSettings SET MaxActorsPerDocumentary = 1, MaxDocumentaryBudget = 999999
            """);
        await Db.InsertCastMemberAsync(documentary.Id, drama.Actors.First().Id);
        await Db.UpdateBudgetAmountAsync(documentary.Details!.BudgetId, 1000001m);
        var saved = await TestPersistence.Movies(Db).GetWithActorsAsync(documentary.Id);
        Assert.Equal(3, saved!.Actors.Count);
        Assert.Equal(1000001m, saved.BudgetAmount);
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task SingleUpgradeFromArchiveOldestReviewsPreservesReviewsAndRemovesReviewTriggers()
    {
        const string baseline = "20261216111403_ArchiveOldestReviews";
        const string upgrade = "20261216131431_MoveReviewPolicyToUnitOfWork";
        var movie = await CreateMovieAsync(reviewCount: 6);
        await Db.Database.MigrateAsync(baseline);
        Assert.Equal(upgrade, (await Db.Database.GetPendingMigrationsAsync()).First());
        await Db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.MovieMetadata SET [Year] = {DateTime.UtcNow.Year - 21} WHERE Id = {movie.Id}");
        Assert.Equal(5, await Db.CountReviewsAsync(movie.Id));
        var archived = await Db.Review.AsNoTracking().SingleAsync(r => r.ArchivedAtUtc != null);

        await Db.Database.MigrateAsync(upgrade);
        var triggers = await Db.Database.SqlQueryRaw<string>(
            "SELECT name AS [Value] FROM sys.triggers WHERE is_ms_shipped = 0").ToArrayAsync();
        Assert.Equal(new[] { "TR_Budget_BusinessLimits", "TR_BusinessRuleSettings" }, triggers.Order());
        Assert.Equal(6, await Db.Review.CountAsync());
        Assert.Equal(archived.ArchivedAtUtc,
            (await Db.Review.AsNoTracking().SingleAsync(r => r.Id == archived.Id)).ArchivedAtUtc);
        var settings = await TestPersistence.Work(Db).GetBusinessRuleSettingsAsync();
        Assert.Equal((20, 10, true), (settings.OlderMovieAgeThreshold, settings.ReviewRefreshIntervalMinutes,
            settings.AutomaticReviewRefreshEnabled));
    }

    [Fact]
    public async Task MigrationCanRollBackAndReapplyWithoutLosingReviews()
    {
        var movie = await CreateMovieAsync(reviewCount: 10);
        var extra = await PrepareReviewAsync("r11");
        await Db.Database.MigrateAsync("20261215182729_EnforceNonNegativeBudget");
        await RejectAsync(51003, () => Db.InsertReviewAsync(movie.Id, extra));
        await Db.Database.MigrateAsync();
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 11");
        await Db.InsertReviewAsync(movie.Id, extra);
        Assert.Equal(11, await Db.CountReviewsAsync(movie.Id));
    }

    [Fact]
    [Trait("TestType", "EF write")]
    public async Task SettingsHistoryKeepsPreviousLimitsWhileValidationReadsOnlyTheCurrentVersion()
    {
        var settings = Db.Set<BusinessRuleSettings>();
        var work = TestPersistence.Work(Db);
        await Db.Database.ExecuteSqlRawAsync(
            "UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerOlderMovie = 6 WHERE Id = 1");
        var current = await settings.SingleAsync();
        Assert.Equal(6, current.MaxReviewsPerOlderMovie);
        Db.Entry(current).Property(s => s.MaxReviewsPerMovie).CurrentValue = 12;
        await work.SaveChangesAsync();

        var active = await work.GetBusinessRuleSettingsAsync();
        Assert.Equal((12, 6), (active.MaxReviewsPerMovie, active.MaxReviewsPerOlderMovie));
        var versions = await settings.TemporalAll()
            .OrderBy(s => EF.Property<DateTime>(s, "ValidFromUtc"))
            .Select(s => new
            {
                s.MaxReviewsPerMovie,
                s.MaxReviewsPerOlderMovie,
                Start = EF.Property<DateTime>(s, "ValidFromUtc"),
                End = EF.Property<DateTime>(s, "ValidToUtc")
            }).ToListAsync();

        Assert.Equal(new[] { (10, 5), (10, 6), (12, 6) },
            versions.Select(v => (v.MaxReviewsPerMovie, v.MaxReviewsPerOlderMovie)));
        Assert.True(versions[0].Start > DateTime.MinValue);
        Assert.Equal(versions[0].End, versions[1].Start);
        Assert.Equal(versions[1].End, versions[2].Start);
        Assert.Equal(DateTime.MaxValue, versions[2].End);
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-008")]
    [Trait("TestCase", "BR-008-T06")]
    public async Task ReviewLimitChangeDoesNotReadTheLockedBudgetTable()
    {
        var movie = await CreateMovieAsync(movieKey: "m01", reviewCount: 2);
        await using var other = CreateContext();
        await other.Database.OpenConnectionAsync();
        await other.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 1000");

        await using var transaction = await Db.Database.BeginTransactionAsync();
        await Db.Database.ExecuteSqlRawAsync("SELECT Id FROM dbo.Budget WITH (TABLOCKX, HOLDLOCK)");
        await SetGeneralLimitAsync(other, 1);
        Assert.Equal(1, await other.CountReviewsAsync(movie.Id));
        await transaction.RollbackAsync();
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-008")]
    [Trait("TestCase", "BR-008-T07")]
    public async Task InvalidOrIncompatibleSettingsRollBackTheEntireChange()
    {
        await CreateMovieAsync(movieKey: "m02", reviewCount: 2);
        await CreateMovieAsync(movieKey: "m01");
        await RejectAsync(51000, () => Db.Database.ExecuteSqlRawAsync("DELETE dbo.BusinessRuleSettings"));
        await RejectAsync(547, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 0"));
        await RejectAsync(547, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = -1"));
        await RejectAsync(547, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = 1000001"));
        // If a review changes before budget validation, this statement will fail with 51009 instead.
        await Db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER dbo.FailUnexpectedRefresh ON dbo.Review AFTER UPDATE AS
            BEGIN
                THROW 51009, 'Review refresh ran before budget validation.', 1;
            END;
            """);
        await RejectAsync(51008, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = 450001, MaxReviewsPerMovie = 1"));
        Assert.False(await Db.Review.AnyAsync(r => r.ArchivedAtUtc != null));
        var saved = await TestPersistence.Work(Db).GetBusinessRuleSettingsAsync();
        Assert.Equal((10, 10, 1000000m, 0m), (saved.MaxReviewsPerMovie, saved.MaxActorsPerDocumentary,
            saved.MaxDocumentaryBudget, saved.MinMovieBudget));
        Assert.Single(await Db.Set<BusinessRuleSettings>().TemporalAll().ToListAsync());
    }

    [Fact]
    [Trait("TestType", "Direct SQL")]
    [Trait("BusinessRule", "BR-008")]
    [Trait("TestCase", "BR-008-T08")]
    public async Task OneLowAmountRejectsTheEntireBudgetBatch()
    {
        var first = await CreateMovieAsync(movieKey: "m01");
        await CreateMovieAsync(movieKey: "m02");
        var id = first.Details!.BudgetId;
        var before = await Db.Set<Budget>().OrderBy(b => b.Id).Select(b => b.Amount).ToListAsync();
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = 100");
        await RejectAsync(51008, () => Db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.Budget SET Amount = CASE WHEN Id = {id} THEN 99.9999 ELSE 100 END"));
        Assert.Equal(before, await Db.Set<Budget>().OrderBy(b => b.Id).Select(b => b.Amount).ToListAsync());
    }

    private static async Task SetGeneralLimitAsync(MovieContext context, int limit)
    {
        var settings = await context.Set<BusinessRuleSettings>().SingleAsync();
        context.Entry(settings).Property(s => s.MaxReviewsPerMovie).CurrentValue = limit;
        await TestPersistence.Work(context).SaveChangesAsync();
    }

    private static async Task RejectAsync(int number, Func<Task> write)
    {
        var error = await Assert.ThrowsAsync<SqlException>(write);
        Assert.Equal(number, error.Number);
    }
}
