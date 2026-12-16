using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Data.Extensions;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
[Trait("TestType", "Unit of work")]
public class BeforeSaveIntegrationTests : DatabaseFixture
{
    [Fact]
    [Trait("BusinessRule", "BR-001")]
    [Trait("TestCase", "BR-001-T11")]
    public async Task TwoPendingMoviesCannotClaimTheSameTitle()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        foreach (var title in new[] { "Lights", "LIGHTS" })
            work.Movies.StageInsert(new MovieDTO
            {
                Title = title, Year = 2025, Duration = 180, GenreId = movie.GenreId
            });

        var failure = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Null(failure.InnerException);
        Assert.Equal(nameof(MovieDTO.Title), failure.Field);
        Assert.Equal(movie.Id, await Db.MovieMetadata.Select(m => m.Id).SingleAsync());
    }

    [Fact]
    [Trait("BusinessRule", "BR-002")]
    [Trait("TestCase", "BR-002-T05")]
    public async Task DuplicateCreditIsRejectedWithoutLoadingTheCast()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        request.Set<Dictionary<string, object>>("MovieActor").Add(new()
        {
            ["MovieId"] = movie.Id, ["ActorId"] = movie.Actors.Single().Id
        });

        var failure = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Null(failure.InnerException);
        Assert.Equal(ErrorMessages.ActorAlreadyAssigned, failure.Message);
        Assert.False(work.HasPendingChanges());
    }

    [Theory]
    [Trait("BusinessRule", "BR-004")]
    [Trait("TestCase", "BR-004-T03")]
    [Trait("BusinessRule", "BR-007")]
    [Trait("TestCase", "BR-007-T03")]
    [InlineData(true, ErrorMessages.MovieAlreadyHasDetails)]
    [InlineData(false, ErrorMessages.BudgetAlreadyAssigned)]
    public async Task DetailsCannotTakeAnExistingMovieOrBudget(bool moveDetails, string expectedMessage)
    {
        var owner = await CreateMovieAsync(movieKey: "m01");
        var other = await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var details = await request.Set<MovieDetails>().SingleAsync(d => d.MovieId == other.Id);
        if (moveDetails) details.MovieId = owner.Id;
        else details.BudgetId = owner.Details!.BudgetId;

        var failure = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Null(failure.InnerException);
        Assert.Equal(expectedMessage, failure.Message);
        var saved = await Db.Set<MovieDetails>().AsNoTracking().SingleAsync(d => d.Id == details.Id);
        Assert.Equal((other.Id, other.Details!.BudgetId), (saved.MovieId, saved.BudgetId));
    }

    [Fact]
    [Trait("BusinessRule", "BR-003")]
    [Trait("TestCase", "BR-003-T09")]
    public async Task TwoPendingReviewsArchiveOneAndRollBackTogether()
    {
        var movie = await CreateMovieAsync(reviewCount: 9);
        var tenth = await PrepareReviewAsync("r10");
        var eleventh = await PrepareReviewAsync("r11");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var review = new ReviewWrite(tenth.ReviewerId, 4);
        await work.Reviews.StageInsertAsync(movie.Id, review);
        await work.Reviews.StageInsertAsync(movie.Id, new ReviewWrite(eleventh.ReviewerId, 5));

        await using var transaction = await request.Database.BeginTransactionAsync();
        await work.SaveChangesAsync();
        Assert.Equal(10, await request.CountReviewsAsync(movie.Id));
        Assert.Equal(11, await request.Review.CountAsync());
        await transaction.RollbackAsync();
        Assert.Equal(9, await Db.CountReviewsAsync(movie.Id));
        Assert.Equal(9, await Db.Review.CountAsync());
    }

    [Fact]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T07")]
    public async Task TwoPendingCastAssignmentsCannotTakeTheLastPlace()
    {
        var movies = await CreateMoviesAsync("CastLimits");
        var documentary = movies.Single(m => m.Genre.Name == "Documentary");
        var drama = movies.Single(m => m.Genre.Name == "Drama");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        foreach (var actor in drama.Actors.ExceptBy(documentary.Actors.Select(a => a.Id), a => a.Id))
            await work.Actors.StageActorAssignmentToMovieAsync(actor.Id, documentary.Id);

        var failure = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Equal(ErrorMessages.GenreActorLimitReached("Documentary", 10), failure.Message);
        Assert.Equal(9, await Db.MovieMetadata.Where(m => m.Id == documentary.Id).Select(m => m.Actors.Count).SingleAsync());
    }

    [Fact]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T08")]
    public async Task NewMovieWithBudgetUsesTemporaryKeysAndTheStoredGenre()
    {
        var original = await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var proposal = new MovieDTO
        {
            Title = "Another film", GenreId = original.GenreId, Genre = "Drama", Year = 2025, Duration = 180,
            LanguageId = original.Details!.LanguageId, Synopsis = "A new documentary.",
            BudgetAmount = 1_000_001m, CurrencyId = original.Details.Budget.CurrencyId
        };
        work.Movies.StageInsert(proposal);
        var failure = await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);
        Assert.Equal(nameof(MovieDTO.BudgetAmount), failure.Field);
        Assert.Equal(1, await Db.MovieMetadata.CountAsync());

        proposal.BudgetAmount = 1_000_000m;
        work.Movies.StageInsert(proposal);
        await work.SaveChangesAsync();
        Assert.Equal(2, await Db.MovieMetadata.CountAsync());
    }

    [Fact]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T09")]
    public async Task BudgetOnlyChangeFindsUntrackedMovieAndRejectsTheWholeSave()
    {
        var movie = await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var budget = await request.Set<Budget>().SingleAsync();
        budget.Amount = 1_000_001m;
        work.Genres.StageInsert("Comedy");

        var failure = await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("EUR", 1_000_000), failure.Message);
        Assert.False(await Db.Genre.AnyAsync(g => g.Name == "Comedy"));
        Assert.Equal(movie.Details!.Budget.Amount, await Db.Set<Budget>().Select(b => b.Amount).SingleAsync());
    }

    [Fact]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T12")]
    public async Task DocumentaryLimitAppliesToANewCurrencyWithoutConversion()
    {
        await CreateMovieAsync(movieKey: "m03");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var budget = await request.Set<Budget>().SingleAsync();
        budget.Currency = new Currencies { Name = "GBP" };
        budget.Amount = 1_000_000m;
        await work.SaveChangesAsync();

        budget.Amount = 1_000_000.0001m;
        var failure = await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);
        Assert.Equal(nameof(MovieDTO.BudgetAmount), failure.Field);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("GBP", 1_000_000m), failure.Message);
        var saved = await Db.Set<Budget>().AsNoTracking().Include(b => b.Currency).SingleAsync();
        Assert.Equal("GBP", saved.Currency.Name);
        Assert.Equal(1_000_000m, saved.Amount);
    }

    [Fact]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T10")]
    public async Task ChangingTheCurrencyNameChecksExistingDocumentaries()
    {
        await CreateMovieAsync(movieKey: "m03");
        var currency = await Db.Set<Currencies>().SingleAsync();
        // Simulate an existing violation written outside the unit of work.
        currency.Name = "GBP";
        (await Db.Set<Budget>().SingleAsync()).Amount = 1_000_001m;
        await Db.SaveChangesAsync();

        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        (await request.Set<Currencies>().SingleAsync()).Name = "USD";
        var failure = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("USD", 1_000_000), failure.Message);
        Assert.Equal("GBP", await Db.Set<Currencies>().Select(c => c.Name).SingleAsync());

        (await request.Set<Currencies>().SingleAsync()).Name = "USD";
        (await request.Set<Budget>().SingleAsync()).Amount = 1_000_000m;
        await work.SaveChangesAsync();
        var saved = await Db.Set<Budget>().AsNoTracking().Include(b => b.Currency).SingleAsync();
        Assert.Equal("USD", saved.Currency.Name);
        Assert.Equal(1_000_000m, saved.Amount);
    }

    [Fact]
    [Trait("BusinessRule", "BR-005")]
    [Trait("TestCase", "BR-005-T08")]
    [Trait("BusinessRule", "BR-006")]
    [Trait("TestCase", "BR-006-T11")]
    public async Task LoweringDocumentaryLimitsChecksExistingDataAndPendingCorrections()
    {
        await CreateMovieAsync(movieKey: "m02");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var settings = await request.Set<BusinessRuleSettings>().SingleAsync();
        request.Entry(settings).Property(s => s.MaxActorsPerDocumentary).CurrentValue = 1;
        var cast = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Equal(ErrorMessages.DocumentaryActorLimitReached(1), cast.Message);

        settings = await request.Set<BusinessRuleSettings>().SingleAsync();
        request.Entry(settings).Property(s => s.MaxDocumentaryBudget).CurrentValue = 900_000m;
        var budget = await Assert.ThrowsAsync<BusinessRuleConflictException>(work.SaveChangesAsync);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("SEK", 900_000m), budget.Message);

        settings = await request.Set<BusinessRuleSettings>().SingleAsync();
        request.Entry(settings).Property(s => s.MaxDocumentaryBudget).CurrentValue = 900_000m;
        (await request.Set<Budget>().SingleAsync()).Amount = 900_000m;
        await work.SaveChangesAsync();
        var saved = await work.GetBusinessRuleSettingsAsync();
        Assert.Equal(10, saved.MaxActorsPerDocumentary);
        Assert.Equal(900_000m, saved.MaxDocumentaryBudget);
        Assert.Equal(900_000m, await Db.Set<Budget>().Select(b => b.Amount).SingleAsync());
    }

    [Fact]
    public async Task DevelopmentSeedUsesTheSameLimitsAndPreservesEditsOnRestart()
    {
        await using var services = new ServiceCollection()
            .AddScoped<MovieContext>(_ => CreateContext())
            .AddMovieUnitOfWork()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxDocumentaryBudget = 1");
        var failure = await Assert.ThrowsAsync<BusinessRuleConflictException>(() => services.SeedDataAsync());
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("SEK", 1), failure.Message);
        Assert.False(await Db.MovieMetadata.AnyAsync());
        await Db.Database.ExecuteSqlRawAsync("UPDATE dbo.BusinessRuleSettings SET MaxDocumentaryBudget = 1000000");
        await services.SeedDataAsync();
        var count = await Db.MovieMetadata.CountAsync();
        Assert.True(count > 0);
        var movie = await Db.MovieMetadata.Include(m => m.Reviews).SingleAsync(m => m.Title == "Lost in Time");
        Assert.NotNull(movie.Country);
        movie.Country = null;
        var review = movie.Reviews.First();
        review.Comment = $"Sample review 1 for {movie.Title}.";
        await Db.SaveChangesAsync();

        await services.SeedDataAsync();
        Assert.Equal(count, await Db.MovieMetadata.CountAsync());
        var saved = await Db.MovieMetadata.AsNoTracking().Include(m => m.Reviews).SingleAsync(m => m.Id == movie.Id);
        Assert.Null(saved.Country);
        Assert.Equal(review.Comment, saved.Reviews.Single(r => r.Id == review.Id).Comment);
    }
}
