using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Data.ChangeTracking;
using Xunit;

namespace MovieAPI.Tests.MetaTests.Coverage;

public partial class FrontierCoverageTests
{
    // These fields need only the marker and any length or foreign key checked by the generic tests.
    // Every other field goes through the business assertions below, including newly discovered fields.
    private static bool StandardCaptureIsEnough(string field) => field is
        "Actor.PersonId" or "Actor.StageName" or
        "Languages.Name" or
        "MovieAgeOverride.MovieId" or
        "MovieDetails.LanguageId" or
        "MovieMetadata.Country" or "MovieMetadata.PosterPath" or
        "Person.BirthDate" or
        "Review.Comment" or "Review.ReviewerId";

    public static IEnumerable<object[]> BusinessFields()
    {
        foreach (var (entity, field, state) in Writes())
            if (!StandardCaptureIsEnough($"{entity.ShortName()}.{field.Name}"))
                yield return [entity.Name, field.Name, state];
    }

    [Theory]
    [MemberData(nameof(BusinessFields))]
    public void FrontierCarriesWhatConsumersNeed(string entity, string property, EntityState state)
    {
        using var db = OpenContext();
        var changed = StageWrite(db, entity, property, state);
        var field = $"{changed.EntityEntry.Metadata.ShortName()}.{property}";
        var value = changed.CurrentValue!;
        var capture = db.ChangeTracker.CaptureChanges();
        var frontier = capture.Frontier;
        if (changed.EntityEntry.Entity is BusinessRuleSettings)
            Assert.True(capture.SettingsChanged);

        var settings = frontier.Settings;
        bool modified = state == EntityState.Modified;
        bool captured = field switch
        {
            "Budget.Amount" => frontier.Budgets.Any(b => b.BudgetId == Id && b.Amount == (decimal)value),
            "Budget.CurrencyId" => frontier.Budgets.Any(b => b.BudgetId == Id && b.CurrencyId == (int)value),
            "Currencies.Name" => modified ? frontier.RenamedCurrencies.Contains(Id) : frontier.RenamedCurrencies.IsEmpty,
            "Genre.Name" => frontier.RequiredTexts.Contains(new(TextField.GenreName, IsBlank: false)) &&
                (modified ? frontier.RenamedGenres.Contains(new(Id, (string)value)) : frontier.RenamedGenres.IsEmpty),

            "MovieAgeOverride.CountryCode" => frontier.ViewingCountries.Contains((string)value),
            "MovieAgeOverride.MinimumAge" => frontier.OverrideMinimumAges.Contains((int)value),
            "MovieDetails.BudgetId" => frontier.Details.Any(d => d.DetailsId == Id && d.BudgetId == (int)value),
            "MovieDetails.MovieId" => frontier.Details.Any(d => d.DetailsId == Id && d.MovieId == (int)value),
            "MovieDetails.Synopsis" => frontier.RequiredTexts.Contains(new(TextField.Synopsis, IsBlank: false)),
            "MovieMetadata.DefaultMinimumAge" => frontier.DefaultMinimumAges.Contains((int)value),
            "MovieMetadata.Duration" => frontier.Durations.Contains((int)value),
            "MovieMetadata.GenreId" => frontier.Genres.Contains(new(Id, (int)value)),
            "MovieMetadata.Title" => frontier.Titles.Contains(new(Id, (string)value)),
            "MovieMetadata.Year" => frontier.ReleaseYears.Contains(new(Id, (int)value)),

            "Person.Name" => frontier.RequiredTexts.Contains(new(TextField.Name, IsBlank: false)),
            "Person.LastName" => frontier.RequiredTexts.Contains(new(TextField.LastName, IsBlank: false)),
            "Review.ArchivedAtUtc" => frontier.Reviews.Any(r => r.ReviewId == Id && r.Archived == true),
            "Review.MovieId" => frontier.Reviews.Any(r => r.ReviewId == Id && r.MovieId == (int)value),
            "Review.Rating" => frontier.Ratings.Contains((Rating)value),

            "BusinessRuleSettings.MaxActorsPerDocumentary" => settings.MaxActorsPerDocumentary == (int)value,
            "BusinessRuleSettings.MaxDocumentaryBudget" => settings.MaxDocumentaryBudget == (decimal)value,
            "BusinessRuleSettings.MinMovieBudget" => settings.MinMovieBudget == (decimal)value,
            "BusinessRuleSettings.MaxReviewsPerMovie" => settings.MaxReviewsPerMovie == (int)value,
            "BusinessRuleSettings.MaxReviewsPerOlderMovie" => settings.MaxReviewsPerOlderMovie == (int)value,
            "BusinessRuleSettings.OlderMovieAgeThreshold" => settings.OlderMovieAgeThreshold == (int)value,
            // Scheduling edits invalidate the cache without changing any review limits.
            "BusinessRuleSettings.AutomaticReviewRefreshEnabled" or
            "BusinessRuleSettings.ReviewRefreshIntervalMinutes" => !modified || settings == default,

            _ => throw new Xunit.Sdk.XunitException($"Review {field} for Frontier. Does a consumer need more than " +
                "the field marker, length or foreign key? Add an assertion here or include the field in StandardCaptureIsEnough.")
        };
        Assert.True(captured, $"Frontier missed the business data for {field} = {value} ({state}). Check ChangeFrontierBuilder.");
    }

    [Fact]
    public void RequiredTextKeepsOnlyTheBlankFlagAndLength()
    {
        using var db = OpenContext();
        var details = new MovieDetails { Id = Id, Synopsis = "Original", Language = null!, Budget = null! };
        db.Attach(details);
        details.Synopsis = "  ";
        var changes = db.ChangeTracker.CaptureChanges().Frontier;

        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<RequiredText>());
        Assert.Equal(new RequiredText(TextField.Synopsis, IsBlank: true), Assert.Single(changes.RequiredTexts));
        Assert.Equal(2, Assert.Single(changes.TextLengths).Length);
    }
}
