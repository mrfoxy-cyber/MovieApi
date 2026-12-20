using MovieAPI.Contracts.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Data.Repositories;
using MovieAPI.Services;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class FieldValidationIntegrationTests : DatabaseFixture
{
    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-012")]
    [Trait("TestCase", "BR-012-T03")]
    public async Task UnsupportedViewingCountryRejectsTheWholeSaveAndAllowsACorrection()
    {
        var movie = await CreateMovieAsync();
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        (await request.MovieMetadata.SingleAsync()).Title = "Should roll back";
        request.Add(new MovieAgeOverride { MovieId = movie.Id, CountryCode = "QQ", MinimumAge = 7 });

        await AssertRejectedAsync(work, nameof(MovieMetadata.AgeOverrides));
        Assert.False(await Db.Set<MovieAgeOverride>().AnyAsync());
        Assert.Equal(movie.Title, await Db.MovieMetadata.Select(m => m.Title).SingleAsync());

        request.Add(new MovieAgeOverride { MovieId = movie.Id, CountryCode = "SE", MinimumAge = 0 });
        await work.SaveChangesAsync();
        var saved = await Db.Set<MovieAgeOverride>().SingleAsync();
        Assert.Equal("SE", saved.CountryCode);
        Assert.Equal(0, saved.MinimumAge);
    }

    [Fact]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-012")]
    [Trait("TestCase", "BR-012-T04")]
    public async Task DetachedAgeEditsValidateOnlyWrittenColumns()
    {
        var movie = await CreateMovieAsync();
        var saved = new MovieAgeOverride { MovieId = movie.Id, CountryCode = "SE", MinimumAge = 12 };
        Db.Add(saved);
        await Db.SaveChangesAsync();
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);

        var edit = new MovieAgeOverride { Id = saved.Id, CountryCode = "QQ", MinimumAge = 99 };
        request.Attach(edit).Property(a => a.MinimumAge).IsModified = true;
        await work.SaveChangesAsync();
        request.ChangeTracker.Clear();
        request.Attach(edit).Property(a => a.CountryCode).IsModified = true;
        await AssertRejectedAsync(work, nameof(MovieMetadata.AgeOverrides));

        edit.CountryCode = "FI";
        edit.MinimumAge = -1;
        request.Attach(edit).Property(a => a.CountryCode).IsModified = true;
        await work.SaveChangesAsync();
        request.ChangeTracker.Clear();
        request.Attach(edit).Property(a => a.MinimumAge).IsModified = true;
        await AssertRejectedAsync(work, nameof(MovieMetadata.AgeOverrides));

        (await request.MovieMetadata.SingleAsync()).DefaultMinimumAge = 100;
        await AssertRejectedAsync(work, nameof(MovieMetadata.DefaultMinimumAge));
        var actual = await Db.Set<MovieAgeOverride>().AsNoTracking().SingleAsync();
        Assert.Equal(("FI", 99), (actual.CountryCode, actual.MinimumAge));
    }

    [Fact]
    public async Task SynopsisLimitIncludesTrailingSpacesAndNeverCutsTheSavedText()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        var accepted = new string('a', 4998) + "🎬";
        var tooLong = accepted + " ";
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var details = await request.Set<MovieDetails>().SingleAsync();
        details.Synopsis = accepted;
        await work.SaveChangesAsync();

        details.Synopsis = tooLong;
        await AssertRejectedAsync(work, nameof(MovieDetails.Synopsis));
        var error = await Assert.ThrowsAsync<SqlException>(() => Db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.MovieDetails SET Synopsis = {tooLong} WHERE MovieId = {movie.Id}"));
        Assert.Contains("CK_MovieDetails_Synopsis_Length", error.Message);
        Assert.Equal(accepted, await Db.Set<MovieDetails>().Select(d => d.Synopsis).SingleAsync());
    }

    [Fact]
    public async Task UnitOfWorkChecksLengthsEvenWithoutRequestDtos()
    {
        await CreateMovieAsync(movieKey: "m01", reviewCount: 1);
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        (await request.Set<Currencies>().SingleAsync()).Name = "LONG";
        await AssertRejectedAsync(work, "Name");
        (await request.Set<Languages>().SingleAsync()).Name = new string('x', 101);
        await AssertRejectedAsync(work, "Name");
        (await request.Genre.SingleAsync()).Name = new string('x', 101);
        await AssertRejectedAsync(work, "Name");
        (await request.Set<Person>().FirstAsync()).LastName = new string('x', 101);
        await AssertRejectedAsync(work, "LastName");
        (await request.Actor.FirstAsync()).StageName = new string('x', 201);
        await AssertRejectedAsync(work, "StageName");
        (await request.Review.SingleAsync()).Comment = new string('x', 2001);
        await AssertRejectedAsync(work, "Comment");
    }

    [Theory]
    [InlineData("blank", "Title")]
    [InlineData("padded", "Title")]
    [InlineData("long", "Title")]
    [InlineData("year", "Year")]
    [InlineData("future", "Year")]
    [InlineData("duration", "Duration")]
    [InlineData("country", "Country")]
    public async Task InvalidMovieCannotBeSavedWithoutADto(string input, string field)
    {
        var existing = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var movie = new MovieMetadata { Title = "New movie", Year = 2025, Duration = 120, GenreId = existing.GenreId };
        switch (input)
        {
            case "blank": movie.Title = "   "; break;
            case "padded": movie.Title = " Padded "; break;
            case "long": movie.Title = new string('a', 451); break;
            case "year": movie.Year = -500; break;
            case "future": movie.Year = 3001; break;
            case "duration": movie.Duration = -100; break;
            case "country": movie.Country = new string('b', 101); break;
            default: throw new ArgumentOutOfRangeException(nameof(input));
        }

        request.Add(movie);
        work.Genres.StageInsert("Unrelated");
        await AssertRejectedAsync(work, field);
        Assert.Equal(1, await Db.MovieMetadata.CountAsync());
        Assert.False(await Db.Genre.AnyAsync(g => g.Name == "Unrelated"));
    }

    [Theory]
    [Trait("TestType", "Unit of work")]
    [Trait("BusinessRule", "BR-011")]
    [Trait("TestCase", "BR-011-T04")]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public async Task MissingOrUnknownGenreRejectsTheEntireSave(int genreId)
    {
        await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        request.Add(new MovieMetadata { Title = "New movie", Year = 2025, Duration = 120, GenreId = genreId });
        work.Genres.StageInsert("Unrelated");

        await AssertRejectedAsync(work, nameof(MovieMetadata.GenreId));
        Assert.Equal(1, await Db.MovieMetadata.CountAsync());
        Assert.False(await Db.Genre.AnyAsync(g => g.Name == "Unrelated"));
    }

    [Fact]
    public async Task CreationAndPartialUpdatesUseTheirOwnYearLimits()
    {
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var movie = new MovieMetadata { Title = "Future", Year = 3000, Duration = 1, Genre = new Genre { Name = "Drama" } };
        request.Add(movie);
        await work.SaveChangesAsync();

        request.ChangeTracker.Clear();
        var stub = new MovieMetadata { Id = movie.Id, Title = "" };
        request.Attach(stub);
        stub.Year = 9999;
        await work.SaveChangesAsync();
        stub.Year = 10000;
        await AssertRejectedAsync(work, "Year");

        var saved = await Db.MovieMetadata.SingleAsync();
        Assert.Equal(("Future", 9999, 1), (saved.Title, saved.Year, saved.Duration));
    }

    [Theory]
    [InlineData("Synopsis")]
    [InlineData("LanguageId")]
    [InlineData("CurrencyId")]
    [InlineData("BudgetId")]
    [InlineData("precision")]
    [InlineData("overflow")]
    public async Task InvalidDetailsOrAmountLeaveTheStoredMovieUntouched(string field)
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var details = await request.Set<MovieDetails>().Include(d => d.Budget).SingleAsync();
        switch (field)
        {
            case "Synopsis": details.Synopsis = " "; break;
            case "LanguageId": details.LanguageId = int.MaxValue; break;
            case "CurrencyId": details.Budget.CurrencyId = int.MaxValue; break;
            case "BudgetId": details.BudgetId = int.MaxValue; break;
            case "precision": details.Budget.Amount = 1.12345m; break;
            case "overflow": details.Budget.Amount = 100_000_000_000_000m; break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }

        await AssertRejectedAsync(TestPersistence.Work(request), field is "precision" or "overflow" ? "BudgetAmount" : field);
        var saved = await Db.Set<MovieDetails>().AsNoTracking().Include(d => d.Budget).SingleAsync();
        var original = movie.Details!;
        Assert.Equal((original.Synopsis, original.LanguageId, original.BudgetId, original.Budget.CurrencyId, original.Budget.Amount),
            (saved.Synopsis, saved.LanguageId, saved.BudgetId, saved.Budget.CurrencyId, saved.Budget.Amount));
    }

    [Theory]
    [InlineData("Rating", 99)]
    [InlineData("Rating", 0)]
    [InlineData("ReviewerId", 0)]
    [InlineData("ReviewerId", int.MaxValue)]
    [InlineData("MovieId", int.MaxValue)]
    public async Task InvalidReviewIsRejectedBeforeSql(string field, int value)
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        var reviewer = movie.Actors.First().Person;
        await using var request = CreateContext();
        request.Review.Add(new Review
        {
            MovieId = field == "MovieId" ? value : movie.Id,
            ReviewerId = field == "ReviewerId" ? value : reviewer.Id,
            Rating = field == "Rating" ? (Rating)value : Rating.Good
        });
        await AssertRejectedAsync(TestPersistence.Work(request), field);
        Assert.False(await Db.Review.AnyAsync());
    }

    [Fact]
    public async Task ActorPersonAndGenreWritesRequireNonblankNames()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        work.Actors.StageInsert(new ActorWrite(" ", "Rivera"));
        await AssertRejectedAsync(work, "Name");
        var person = await request.Set<Person>().FirstAsync();
        person.LastName = " ";
        await AssertRejectedAsync(work, "LastName");
        work.Genres.StageInsert(" ");
        await AssertRejectedAsync(work, "Name");
        Assert.Equal(movie.Actors.Count, await Db.Actor.CountAsync());
    }

    [Fact]
    public async Task BlankGenreProducesTheSameErrorBeforeStagingAndDuringSave()
    {
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var genres = ServiceManager.Create(work).Genres;

        var result = await genres.CreateGenreAsync(new GenreCreateDTO { Name = " " });
        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(nameof(Genre.Name), result.Field);
        Assert.Equal(ErrorMessages.GenreNameRequired, result.Message);
        Assert.False(work.HasPendingChanges());

        work.Genres.StageInsert("Unrelated");
        work.Genres.StageInsert(" ");
        var rejected = await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);
        Assert.Equal(result.Field, rejected.Field);
        Assert.Equal(result.Message, rejected.Message);
        Assert.False(work.HasPendingChanges());
        Assert.False(await Db.Genre.AnyAsync(g => g.Name == "Unrelated" || g.Name == ""));
    }

    [Fact]
    public async Task IncompleteDtoFailsBeforeChangingTheTrackedMovie()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var work = TestPersistence.Work(request);
        var input = new MovieDTO { Id = movie.Id, Title = "Changed", GenreId = movie.GenreId, Synopsis = "Partial" };
        var error = await Assert.ThrowsAsync<BusinessRuleValidationException>(() => work.Movies.StageUpdateAsync(input));
        Assert.Equal(["BudgetAmount", "CurrencyId", "LanguageId"], error.Errors!.Keys.Order());
        Assert.False(work.HasPendingChanges());
    }

    [Fact]
    public async Task ServiceReportsTheRatingFieldWhenHttpValidationIsSkipped()
    {
        var movie = await CreateMovieAsync(movieKey: "m01");
        await using var request = CreateContext();
        var services = ServiceManager.Create(TestPersistence.Work(request));
        var result = await services.Reviews.CreateReviewAsync(movie.Id,
            new ReviewCreateDTO { ReviewerId = movie.Actors.First().Person.Id, Rating = 99 });
        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal("Rating", result.Field);
        Assert.False(await Db.Review.AnyAsync());
    }

    private static async Task AssertRejectedAsync(UnitOfWork work, string field)
    {
        var error = await Assert.ThrowsAsync<BusinessRuleValidationException>(work.SaveChangesAsync);
        Assert.Equal(field, error.Field);
        Assert.False(work.HasPendingChanges());
    }
}
