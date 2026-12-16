using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.ServiceResults;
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
        var reviews = ServiceManager.Create(new UnitOfWork(first)).Reviews;
        var competing = ServiceManager.Create(new UnitOfWork(second)).Reviews;

        var results = await Task.WhenAll(
            reviews.CreateReviewAsync(movie.Id, new ReviewCreateDTO { ReviewerId = a.ReviewerId, Rating = 4 }),
            competing.CreateReviewAsync(movie.Id, new ReviewCreateDTO { ReviewerId = b.ReviewerId, Rating = 4 }));

        Assert.All(results, r => Assert.True(r.IsSuccess, r.Message));
        Assert.Equal(3, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(4, await Db.Review.CountAsync());
        Assert.Equal(movie.Reviews.Min(r => r.Id),
            await Db.Review.Where(r => r.ArchivedAtUtc != null).Select(r => r.Id).SingleAsync());

        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 4");
        var added = await reviews.CreateReviewAsync(movie.Id, new ReviewCreateDTO { ReviewerId = b.ReviewerId, Rating = 4 });
        Assert.True(added.IsSuccess, added.Message);
        Assert.Equal(4, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(5, await Db.Review.CountAsync());
    }

    [Fact]
    [Trait("TestType", "Concurrency")]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T08")]
    public async Task UncommittedReviewPreventsAnIncompatibleSettingsChange()
    {
        var movie = await CreateMovieAsync(reviewCount: 2);
        var review = await PrepareReviewAsync("r03");
        await using var other = CreateContext();
        await other.Database.OpenConnectionAsync();
        await using var transaction = await Db.Database.BeginTransactionAsync();
        await Db.InsertReviewAsync(movie.Id, review);
        const string lower = "UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 2";
        await other.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 500");
        await RejectAsync(1222, () => other.Database.ExecuteSqlRawAsync(lower));
        await transaction.CommitAsync();
        await RejectAsync(51003, () => other.Database.ExecuteSqlRawAsync(lower));
        Assert.Equal(10, (await new UnitOfWork(other).GetBusinessRuleSettingsAsync()).MaxReviewsPerMovie);
        Assert.Equal(3, await Db.CountReviewsAsync(movie.Id));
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
        var services = ServiceManager.Create(new UnitOfWork(request));
        var result = await services.Actors.AddActorToMovieAsync(documentary.Id, actor.Id);
        Assert.Equal(ServiceError.Conflict, result.Error);
        Assert.Equal(ErrorMessages.GenreActorLimitReached("Documentary", 1), result.Message);
        var patch = new JsonPatchDocument<MovieDTO>();
        patch.Replace(m => m.GenreId, documentary.GenreId);
        var changed = await services.Movies.PatchMovieAsync(drama.Id, patch);
        Assert.Equal(ServiceError.Validation, changed.Error);
        Assert.Equal(ErrorMessages.DocumentaryActorLimitReached(1), changed.Message);

        var renamed = await services.Genres.UpdateGenreAsync(drama.GenreId, new GenreUpdateDTO { Name = "Documentary" });
        Assert.Equal(ServiceError.Conflict, renamed.Error);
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
        var movies = ServiceManager.Create(new UnitOfWork(request)).Movies;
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
            var patch = new JsonPatchDocument<MovieDTO>();
            patch.Replace(m => m.BudgetAmount, amount);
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
            var movies = ServiceManager.Create(new UnitOfWork(request)).Movies;
            var patch = new JsonPatchDocument<MovieDTO>();
            patch.Replace(m => m.GenreId, genre);
            patch.Replace(m => m.BudgetAmount, amount);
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
            ServiceManager.Create(new UnitOfWork(first)).Actors.AddActorToMovieAsync(documentary.Id, drama.Actors.First().Id),
            ServiceManager.Create(new UnitOfWork(second)).Actors.AddActorToMovieAsync(documentary.Id, drama.Actors.Last().Id));

        Assert.Single(results, r => r.IsSuccess);
        Assert.Single(results, r => r.Error == ServiceError.Conflict);
        var saved = await new MovieRepository(Db).GetWithActorsAsync(documentary.Id);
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
        var services = ServiceManager.Create(new UnitOfWork(request));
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
        var saved = await new MovieRepository(Db).GetWithActorsAsync(documentary.Id);
        Assert.Equal(3, saved!.Actors.Count);
        Assert.Equal(1000001m, saved.BudgetAmount);
        await transaction.RollbackAsync();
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
        var work = new UnitOfWork(Db);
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
    public async Task InvalidOrIncompatibleSettingsRollBackTheEntireChange()
    {
        await CreateMovieAsync(movieKey: "m02", reviewCount: 2);
        await CreateMovieAsync(movieKey: "m01");
        await RejectAsync(51000, () => Db.Database.ExecuteSqlRawAsync("DELETE dbo.BusinessRuleSettings"));
        await RejectAsync(547, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 0"));
        await RejectAsync(547, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = -1"));
        await RejectAsync(547, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = 1000001"));
        await RejectAsync(51003, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxReviewsPerMovie = 1"));
        await RejectAsync(51008, () => Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MinMovieBudget = 450001, MaxReviewsPerMovie = 5"));
        var saved = await new UnitOfWork(Db).GetBusinessRuleSettingsAsync();
        Assert.Equal((10, 10, 1000000m, 0m), (saved.MaxReviewsPerMovie, saved.MaxActorsPerDocumentary,
            saved.MaxDocumentaryBudget, saved.MinMovieBudget));
        Assert.Single(await Db.Set<BusinessRuleSettings>().TemporalAll().ToListAsync());
    }

    private static async Task RejectAsync(int number, Func<Task> write)
    {
        var error = await Assert.ThrowsAsync<SqlException>(write);
        Assert.Equal(number, error.Number);
    }
}
