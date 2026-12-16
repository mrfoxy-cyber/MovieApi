using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.Validation;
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
            var error = Assert.IsType<ValidationError>(validation.ValidateField(new RequiredText(field, value)));
            Assert.Equal(property, error.Field);
            Assert.Equal(message, error.Message);
        }
        Assert.Null(validation.ValidateField(new RequiredText(field, "River")));
    }

    [Theory]
    [InlineData("  ", ErrorMessages.MovieTitleRequired)]
    [InlineData(" Lights", ErrorMessages.MovieTitleNotTrimmed)]
    public void InvalidTitleFormatIdentifiesTheTitleField(string title, string message)
    {
        var error = Assert.IsType<ValidationError>(validation.ValidateField(new MovieTitle(title)));
        Assert.Equal(nameof(MovieMetadata.Title), error.Field);
        Assert.Equal(message, error.Message);
    }

    [Fact]
    public void CreationAndUpdateUseDistinctYearLimits()
    {
        Assert.Null(validation.ValidateField(new ReleaseYear(3001, Creating: false)));
        var error = Assert.IsType<ValidationError>(validation.ValidateField(new ReleaseYear(3001, Creating: true)));
        Assert.Equal(ErrorMessages.MovieCreationYearOutOfRange, error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void RatingsMustBelongToTheDefinedScale(int value)
    {
        var error = Assert.IsType<ValidationError>(validation.ValidateField(new ReviewRating((Rating)value)));
        Assert.Equal(nameof(Review.Rating), error.Field);
        Assert.Equal(ErrorMessages.RatingOutOfRange, error.Message);
        Assert.Null(validation.ValidateField(new ReviewRating(Rating.Poor)));
        Assert.Null(validation.ValidateField(new ReviewRating(Rating.Excellent)));
    }

    [Fact]
    public void BudgetFormatCanBeCheckedWithoutReadingTheConfiguredMinimum()
    {
        Assert.Null(validation.ValidateField(new BudgetAmount(0m)));
        Assert.Null(validation.ValidateField(new BudgetAmount(99_999_999_999_999.9999m)));
        foreach (var (amount, message) in new[]
        {
            (-1m, ErrorMessages.BudgetAmountNegative),
            (0.00001m, ErrorMessages.BudgetAmountTooPrecise),
            (100_000_000_000_000m, ErrorMessages.BudgetAmountTooLarge)
        })
        {
            var error = Assert.IsType<ValidationError>(validation.ValidateField(new BudgetAmount(amount)));
            Assert.Equal(nameof(MovieDTO.BudgetAmount), error.Field);
            Assert.Equal(message, error.Message);
        }
    }

    [Fact]
    public void MissingGenreTakesPrecedenceOverPartialDetails()
    {
        var movie = new MovieDTO { Synopsis = "A story" };
        var error = validation.ValidateMovieWrite(movie, updateDetails: true, out var writeDetails);
        Assert.Equal(new ValidationError(ErrorMessages.GenreIdRequired, nameof(movie.GenreId)), error);
        Assert.False(writeDetails);
    }

    [Fact]
    public void MetadataOnlyWriteSkipsDetailsAndARequestedGroupMustBeComplete()
    {
        var movie = new MovieDTO { GenreId = 1, Synopsis = "A story" };
        Assert.Null(validation.ValidateMovieWrite(movie, updateDetails: false, out var writeDetails));
        Assert.False(writeDetails);
        var error = Assert.IsType<ValidationError>(validation.ValidateMovieWrite(movie, updateDetails: true, out writeDetails));
        Assert.False(writeDetails);
        Assert.Equal(nameof(movie.LanguageId), error.Field);
        Assert.Equal(ErrorMessages.LanguageIdRequired, error.Message);
        movie.LanguageId = 1;
        movie.CurrencyId = 1;
        movie.BudgetAmount = 0;
        Assert.Null(validation.ValidateMovieWrite(movie, updateDetails: true, out writeDetails));
        Assert.True(writeDetails);
    }
}
