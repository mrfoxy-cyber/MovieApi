using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

namespace MovieAPI.Services;

internal sealed class MovieDraft
{
    private readonly Movie movie;
    private readonly MoviePatchDTO proposed;
    private JsonPatchDocument<MoviePatchDTO>? PatchDocument { get; init; }
    private enum Field { Title, Year, Genre, Duration, Synopsis, Language, BudgetAmount, Currency }
    private HashSet<Field>? validatedFields;
    private Genre genre;
    private sealed record ValidatedDetails(string Synopsis, Languages Language, Currencies Currency, decimal Amount);
    private ValidatedDetails? validatedDetails;

    private MovieDraft(Movie movie, MoviePatchDTO proposed)
    {
        this.movie = movie;
        this.proposed = proposed;
        genre = movie.Genre;
        validatedFields = null;
        validatedDetails = null;
    }

    public static MovieDraft ForUpdate(Movie movie, MovieUpdateDTO request) =>
        new(movie, new MoviePatchDTO { Movie = request, Details = new MovieDetailsPatchFields() });

    public static MovieDraft ForPatch(Movie movie, JsonPatchDocument<MoviePatchDTO> document) =>
        new(movie, DtoMapper.ToMoviePatchDTO(movie)) { PatchDocument = document };

    public async Task<ServiceResult<MovieDTO>?> ValidateMovieDraftAsync(IUnitOfwork unitOfWork)
    {
        if (PatchDocument is null) return await ValidateUpdateAsync(unitOfWork);

        var error = PatchService.Apply(PatchDocument, proposed, fieldDepth: 2,
            invalidOperationMessage: "Use replace with an individual movie or details field.");
        if (error is not null) return InvalidMovie(error.ErrorMessage!, error.MemberNames.FirstOrDefault());
        var requested = ReadRequestedFields(PatchDocument);

        var fields = proposed.Movie;
        if (requested.Contains(Field.Title) && fields.Title != movie.Title)
        {
            var titleError = await ValidateUniqueTitleAsync(unitOfWork.Movies, fields.Title, movie.Id);
            if (titleError is not null) return titleError;
        }

        var requestedGenre = movie.Genre;
        if (requested.Contains(Field.Genre) && fields.GenreId != movie.GenreId)
            requestedGenre = await unitOfWork.Genres.GetGenreAsync(fields.GenreId);
        if (requestedGenre is null) return InvalidMovie("The genre does not exist.", "GenreId");

        var proposedMovie = new Movie { Title = fields.Title, Genre = requestedGenre };
        var castError = ValidateCastLimit(proposedMovie, movie.Actors.Count);
        if (castError is not null) return castError;

        // A genre change can change the budget limit even when no detail fields were requested.
        var genreChangedWithDetails = requestedGenre.Id != movie.GenreId && movie.Details is not null;
        var editsDetails = requested.Overlaps([Field.Synopsis, Field.Language, Field.BudgetAmount, Field.Currency]);
        if (editsDetails || genreChangedWithDetails)
        {
            var detailsError = await ValidateDetailsAsync(unitOfWork, proposedMovie, requested);
            if (detailsError is not null) return detailsError;
        }

        genre = requestedGenre;
        validatedFields = requested;
        return null;
    }

    private async Task<ServiceResult<MovieDTO>?> ValidateUpdateAsync(IUnitOfwork unitOfWork)
    {
        var request = proposed.Movie;
        var error = PatchService.ValidateFields(request);
        if (error is not null) return InvalidMovie(error.ErrorMessage!, error.MemberNames.FirstOrDefault());

        var found = await unitOfWork.Genres.GetGenreAsync(request.GenreId);
        if (found is null)
            return InvalidMovie("The genre does not exist.", nameof(MovieUpdateDTO.GenreId));

        var candidate = new Movie
        {
            Id = movie.Id,
            Title = request.Title,
            Year = request.Year,
            Duration = request.Duration,
            Genre = found,
            GenreId = found.Id,
            Actors = movie.Actors,
            Details = movie.Details
        };
        var ruleError = await ValidateFullMovieAsync(unitOfWork.Movies, candidate, movie.Id);
        if (ruleError is not null) return ruleError;

        genre = found;
        validatedFields = [Field.Title, Field.Year, Field.Genre, Field.Duration];
        return null;
    }

    internal static async Task<ServiceResult<MovieDTO>?> ValidateFullMovieAsync(
        IMovieRepository movies, Movie candidate, int? currentMovieId = null)
    {
        var titleError = await ValidateUniqueTitleAsync(movies, candidate.Title, currentMovieId);
        if (titleError is not null) return titleError;

        var castError = ValidateCastLimit(candidate, candidate.Actors.Count);
        if (castError is not null) return castError;

        return candidate.Details?.Budget is Budget budget
            ? ValidateBudgetLimit(candidate, budget.Amount, budget.Currency.Name)
            : null;
    }

    // Record which fields to apply. The proposed DTO already holds their final values.
    private static HashSet<Field> ReadRequestedFields(JsonPatchDocument<MoviePatchDTO> patchDocument)
    {
        var requested = new HashSet<Field>();
        foreach (var operation in patchDocument.Operations)
        {
            switch (operation.path.ToLowerInvariant())
            {
                case "/movie/title":
                    requested.Add(Field.Title);
                    break;
                case "/movie/year":
                    requested.Add(Field.Year);
                    break;
                case "/movie/genreid":
                    requested.Add(Field.Genre);
                    break;
                case "/movie/duration":
                    requested.Add(Field.Duration);
                    break;
                case "/details/synopsis":
                    requested.Add(Field.Synopsis);
                    break;
                case "/details/languageid":
                    requested.Add(Field.Language);
                    break;
                case "/details/budgetamount":
                    requested.Add(Field.BudgetAmount);
                    break;
                case "/details/currencyid":
                    requested.Add(Field.Currency);
                    break;
            }
        }
        return requested;
    }

    private async Task<ServiceResult<MovieDTO>?> ValidateDetailsAsync(
        IUnitOfwork unitOfWork, Movie proposedMovie, HashSet<Field> requested)
    {
        var fields = proposed.Details;
        switch (fields)
        {
            case { LanguageId: null }:
                return InvalidMovie("Language ID is required.", nameof(fields.LanguageId));

            case { CurrencyId: null }:
                return InvalidMovie("Currency ID is required.", nameof(fields.CurrencyId));

            case { BudgetAmount: null }:
                return InvalidMovie("Budget amount is required.", nameof(fields.BudgetAmount));

            case var _ when string.IsNullOrWhiteSpace(fields.Synopsis):
                return InvalidMovie("Synopsis is required.", nameof(fields.Synopsis));

            case { BudgetAmount: < 0 }:
                return InvalidMovie("Budget amount cannot be negative.", nameof(fields.BudgetAmount));

            case { BudgetAmount: > 99_999_999_999_999.9999m }:
                return InvalidMovie("Budget amount cannot exceed 99,999,999,999,999.9999.", nameof(fields.BudgetAmount));

            case { BudgetAmount: decimal value } when decimal.Round(value, 4) != value:
                return InvalidMovie("Budget amount can have at most four decimal places.", nameof(fields.BudgetAmount));
        }

        var languageId = fields.LanguageId.Value;
        var currencyId = fields.CurrencyId.Value;
        var amount = fields.BudgetAmount.Value;
        var details = movie.Details;

        var language = details?.Language;
        if (requested.Contains(Field.Language) && details?.LanguageId != languageId)
            language = await unitOfWork.Movies.GetLanguageAsync(languageId);

        var currency = details?.Budget.Currency;
        if (language is not null && requested.Contains(Field.Currency) && details?.Budget.CurrencyId != currencyId)
            currency = await unitOfWork.Movies.GetCurrencyAsync(currencyId);

        switch (language, currency)
        {
            case (null, _):
                return InvalidMovie("The language does not exist.", "LanguageId");

            case (_, null):
                return InvalidMovie("The currency does not exist.", "CurrencyId");

            case (_, { } foundCurrency) when
                ValidateBudgetLimit(proposedMovie, amount, foundCurrency.Name) is { } budgetError:
                return budgetError;

            default:
                validatedDetails = new ValidatedDetails(fields.Synopsis, language, currency, amount);
                return null;
        }
    }

    private static async Task<ServiceResult<MovieDTO>?> ValidateUniqueTitleAsync(
        IMovieRepository movies, string title, int? currentMovieId)
    {
        var matches = await movies.GetFilteredAsync(
            genre: null, year: null, actor: null, title: title, paging: new PagingParameters { PageSize = 2 });

        if (matches.Items.Any(movie => movie.Id != currentMovieId))
            return ServiceResult<MovieDTO>.Failure(ServiceError.Conflict,
                $"A movie with the title '{title}' already exists.", nameof(MovieUpdateDTO.Title));

        return null;
    }

    private static ServiceResult<MovieDTO>? ValidateCastLimit(Movie proposedMovie, int actorCount) =>
        proposedMovie.CastLimit is int limit && actorCount > limit
            ? InvalidMovie($"A {proposedMovie.Genre.Name} movie can have at most {limit} actors.", nameof(MovieUpdateDTO.GenreId))
            : null;

    private static ServiceResult<MovieDTO>? ValidateBudgetLimit(Movie proposedMovie, decimal amount, string currency) =>
        proposedMovie.GetBudgetLimit(currency) is decimal limit && amount > limit
            ? InvalidMovie($"A {proposedMovie.Genre.Name} budget cannot exceed {limit} {currency}.", nameof(MovieDetailsPatchFields.BudgetAmount))
            : null;

    private static ServiceResult<MovieDTO> InvalidMovie(string message, string? field = null) =>
        ServiceResult<MovieDTO>.Failure(ServiceError.Validation, message, field);

    public Movie Apply()
    {
        var requested = validatedFields ?? throw new InvalidOperationException("Validate the movie draft before applying it.");
        if (requested.Contains(Field.Title)) movie.Title = proposed.Movie.Title;
        if (requested.Contains(Field.Year)) movie.Year = proposed.Movie.Year;
        if (requested.Contains(Field.Duration)) movie.Duration = proposed.Movie.Duration;
        if (requested.Contains(Field.Genre))
        {
            movie.Genre = genre;
            movie.GenreId = genre.Id;
        }
        if (validatedDetails is not null) ApplyValidatedDetails(validatedDetails);
        return movie;
    }

    private void ApplyValidatedDetails(ValidatedDetails changes)
    {
        var details = movie.Details;
        var budget = details?.Budget ?? new Budget();
        budget.Amount = changes.Amount;
        budget.Currency = changes.Currency;
        budget.CurrencyId = changes.Currency.Id;
        if (details is null)
            movie.Details = new MovieDetails { Synopsis = changes.Synopsis, Language = changes.Language, LanguageId = changes.Language.Id, Budget = budget };
        else
        {
            details.Synopsis = changes.Synopsis;
            details.Language = changes.Language;
            details.LanguageId = changes.Language.Id;
            details.Budget = budget;
        }
    }
}
