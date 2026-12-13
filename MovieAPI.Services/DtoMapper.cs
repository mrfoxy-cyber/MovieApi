using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;

namespace MovieAPI.Services;

// Manual mapping stays in the service layer, shared by its operations.
internal static class DtoMapper
{
    public static PersonDTO ToPersonDTO(Person person) => new()
    {
        Id = person.Id,
        Name = person.Name,
        LastName = person.LastName,
        BirthDate = person.BirthDate == default ? null : person.BirthDate
    };

    public static ActorDTO ToActorDTO(Actor actor) => new()
    {
        Id = actor.Id,
        StageName = actor.StageName,
        Name = actor.Person.Name,
        LastName = actor.Person.LastName,
        BirthDate = actor.Person.BirthDate == default ? null : actor.Person.BirthDate
    };

    public static MovieDTO ToMovieDTO(Movie movie) => new()
    {
        Id = movie.Id,
        Title = movie.Title,
        Year = movie.Year,
        Genre = movie.Genre.Name,
        Duration = movie.Duration
    };

    public static MoviePatchDTO ToMoviePatchDTO(Movie movie) => new()
    {
        Movie = new MovieUpdateDTO
        {
            Title = movie.Title,
            Year = movie.Year,
            GenreId = movie.GenreId,
            Duration = movie.Duration
        },
        Details = new MovieDetailsPatchFields
        {
            Synopsis = movie.Details?.Synopsis,
            LanguageId = movie.Details?.LanguageId,
            BudgetAmount = movie.Details?.Budget.Amount,
            CurrencyId = movie.Details?.Budget.CurrencyId
        }
    };

    public static ReviewDTO ToReviewDTO(Review review) => new()
    {
        Id = review.Id,
        ReviewerName = $"{review.Reviewer.Name} {review.Reviewer.LastName}",
        Comment = review.Comment,
        Rating = (int)review.Rating
    };

    public static GenreDTO ToGenreDTO(Genre genre) => new()
    {
        Id = genre.Id,
        Name = genre.Name
    };
}
