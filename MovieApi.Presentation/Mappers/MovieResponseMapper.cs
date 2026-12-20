using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.Contracts.DTOs;
using MovieAPI.ApiContracts.Movies;
using MovieAPI.Core.Rules;
using MovieAPI.Presentation.Responses;

namespace MovieAPI.Presentation.Mappers;

public static class MovieResponseMapper
{
    public static MovieSummaryResponse ToSummaryResponse(this MovieSummaryDTO movie)
    {
        return new MovieSummaryResponse(
            Id: movie.Id,
            Title: movie.Title,
            Year: movie.Year,
            Duration: movie.Duration,
            Country: movie.Country,
            GenreId: movie.GenreId,
            Genre: movie.Genre,
            PosterUrl: movie.PosterPath
        );
    }

    public static MovieLookupResponse ToLookupResponse(
        this MovieDTO movie, bool withActors, bool withReviews, bool withDetails, string? viewingCountry = null)
    {
        return new MovieLookupResponse(movie.ToSummaryResponse())
        {
            WithDetails = withDetails,
            DefaultMinimumAge = withDetails ? movie.DefaultMinimumAge : null,
            AgeOverrides = withDetails ? movie.AgeOverrides.Select(a => new CountryAgeRating(a.CountryCode, a.MinimumAge)).ToArray() : null,
            MinimumAge = withDetails || viewingCountry is not null
                ? MovieAgeRules.Resolve(movie.DefaultMinimumAge, movie.AgeOverrides, viewingCountry) : null,
            Synopsis = withDetails ? movie.Synopsis : null,
            LanguageId = withDetails ? movie.LanguageId : null,
            Language = withDetails ? movie.Language : null,
            BudgetAmount = withDetails ? movie.BudgetAmount : null,
            CurrencyId = withDetails ? movie.CurrencyId : null,
            Currency = withDetails ? movie.Currency : null,
            Actors = withActors ? movie.Actors.Select(actor => new MovieActorResponse(
                actor.Id, actor.StageName, actor.Name, actor.LastName, actor.BirthDate)).ToArray() : null,
            Reviews = withReviews ? movie.Reviews.Select(review => new MovieReviewResponse(
                review.Id, review.ReviewerName, review.Comment, review.Rating)).ToArray() : null
        };
    }
}
