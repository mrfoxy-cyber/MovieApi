using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Services.Validation;
using Xunit;

namespace MovieAPI.Tests.Validation;

[Trait("Priority", "Critical")]
public class ValidationServiceTests
{
    private readonly IValidationService validation = new ValidationService();

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData(" Drama ", "Drama")]
    public void TrimmingPreservesTheDifferenceBetweenNullAndEmpty(string? input, string? expected)
    {
        var create = new MovieCreateDTO { Title = input, Country = input, Genre = input };
        var update = new MovieUpdateDTO { Title = input, Country = input, Genre = input };
        var movie = new MovieDTO { Title = input!, Country = input, Genre = input };
        Assert.Equal((expected, expected, expected), (create.Title, create.Country, create.Genre));
        Assert.Equal((expected, expected, expected), (update.Title, update.Country, update.Genre));
        Assert.Equal((expected, expected, expected), (movie.Title, movie.Country, movie.Genre));
        Assert.Equal(expected, new GenreCreateDTO { Name = input! }.Name);
        Assert.Equal(expected, new GenreUpdateDTO { Name = input! }.Name);
        Assert.Equal(expected, new GenreDTO { Name = input! }.Name);
    }

    [Theory]
    [InlineData(TextField.Name, nameof(Person.Name), ErrorMessages.NameRequired)]
    [InlineData(TextField.LastName, nameof(Person.LastName), ErrorMessages.LastNameRequired)]
    [InlineData(TextField.GenreName, nameof(Genre.Name), ErrorMessages.GenreNameRequired)]
    [InlineData(TextField.Synopsis, nameof(MovieDetails.Synopsis), ErrorMessages.SynopsisRequired)]
    public void RequiredFieldsUseTheirOwnMessageAndAcceptNonblankText(TextField field, string property, string message)
    {
        foreach (var value in new string?[] { null, "", " \t\n" })
        {
            var error = Assert.Single(validation.ValidateFields(new() { RequiredTexts = [new(field, value)] }));
            Assert.Equal(property, error.Field);
            Assert.Equal(message, error.Message);
        }
        Assert.Empty(validation.ValidateFields(new() { RequiredTexts = [new(field, "River")] }));
    }

    [Theory]
    [InlineData("  ", ErrorMessages.MovieTitleRequired)]
    [InlineData(" Lights", ErrorMessages.MovieTitleNotTrimmed)]
    public void InvalidTitleFormatIdentifiesTheTitleField(string title, string message)
    {
        var error = Assert.Single(validation.ValidateFields(new() { Titles = [new(1, title)] }));
        Assert.Equal(nameof(MovieMetadata.Title), error.Field);
        Assert.Equal(message, error.Message);
    }

    [Fact]
    public void CreationAndUpdateUseDistinctYearLimits()
    {
        var changes = new ChangeFrontier { ReleaseYears = [new(7, 3001)] };
        Assert.Empty(validation.ValidateFields(changes));
        var added = changes with { Added = new([(typeof(MovieMetadata), 7)]) };
        var error = Assert.Single(validation.ValidateFields(added));
        Assert.Equal(ErrorMessages.MovieCreationYearOutOfRange, error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void RatingsMustBelongToTheDefinedScale(int value)
    {
        var error = Assert.Single(validation.ValidateFields(new() { Ratings = [(Rating)value] }));
        Assert.Equal(nameof(Review.Rating), error.Field);
        Assert.Equal(ErrorMessages.RatingOutOfRange, error.Message);
        Assert.Empty(validation.ValidateFields(new() { Ratings = [Rating.Poor, Rating.Excellent] }));
    }

    [Fact]
    public void BudgetFormatCanBeCheckedWithoutReadingTheConfiguredMinimum()
    {
        Assert.Empty(validation.ValidateFields(new() { Budgets = [new(1, 0m, null), new(2, 99_999_999_999_999.9999m, null)] }));
        foreach (var (amount, message) in new[]
        {
            (-1m, ErrorMessages.BudgetAmountNegative),
            (0.00001m, ErrorMessages.BudgetAmountTooPrecise),
            (100_000_000_000_000m, ErrorMessages.BudgetAmountTooLarge)
        })
        {
            var error = Assert.Single(validation.ValidateFields(new() { Budgets = [new(1, amount, null)] }));
            Assert.Equal(nameof(MovieDTO.BudgetAmount), error.Field);
            Assert.Equal(message, error.Message);
        }
    }

    [Fact]
    public void MissingGenreAndPartialDetailsAreReportedTogether()
    {
        var movie = new MovieDTO { Synopsis = "A story" };
        var errors = validation.ValidateMovieWrite(movie, updateDetails: true, out var writeDetails);
        Assert.Contains(new ValidationError(ErrorMessages.GenreIdRequired, nameof(movie.GenreId)), errors);
        Assert.Equal(["BudgetAmount", "CurrencyId", "GenreId", "LanguageId"], errors.Select(e => e.Field).Order());
        Assert.False(writeDetails);
    }

    [Fact]
    public void MetadataOnlyWriteSkipsDetailsAndARequestedGroupMustBeComplete()
    {
        var movie = new MovieDTO { GenreId = 1, Synopsis = "A story" };
        Assert.Empty(validation.ValidateMovieWrite(movie, updateDetails: false, out var writeDetails));
        Assert.False(writeDetails);
        var errors = validation.ValidateMovieWrite(movie, updateDetails: true, out writeDetails);
        Assert.False(writeDetails);
        Assert.Equal(["BudgetAmount", "CurrencyId", "LanguageId"], errors.Select(e => e.Field).Order());
        Assert.Contains(new ValidationError(ErrorMessages.LanguageIdRequired, nameof(movie.LanguageId)), errors);
        movie.LanguageId = 1;
        movie.CurrencyId = 1;
        movie.BudgetAmount = 0;
        Assert.Empty(validation.ValidateMovieWrite(movie, updateDetails: true, out writeDetails));
        Assert.True(writeDetails);
    }
}
