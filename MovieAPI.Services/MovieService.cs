using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

internal sealed class MovieService(IUnitOfwork unitOfWork) : IMovieService
{
    public Task<PagedResult<MovieSummaryDTO>> GetMoviesAsync(string? genre = null, int? year = null,
        string? actor = null, string? title = null, PagingParameters? paging = null) =>
        unitOfWork.Movies.GetFilteredAsync(genre, year, actor, title, paging ?? new PagingParameters());

    public Task<MovieDTO?> GetMovieByIdAsync(int id) => unitOfWork.Movies.GetDetailsAsync(id);
    public Task<MovieDTO?> GetMovieWithActorsAsync(int id) => GetMovieByIdAsync(id);
    public Task<MovieDTO?> GetMovieDetailsAsync(int id) => GetMovieByIdAsync(id);

    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateDTO request)
    {
        var proposed = new MovieDTO
        {
            Title = request.Title,
            Year = request.Year,
            Duration = request.Duration,
            Country = request.Country,
            GenreId = request.GenreId,
            Genre = request.Genre,
            Synopsis = request.Synopsis,
            LanguageId = request.LanguageId,
            BudgetAmount = request.BudgetAmount,
            CurrencyId = request.CurrencyId
        };
        var error = await ValidateAsync(proposed, null, true);
        if (error is not null) return error;
        var afterSave = await unitOfWork.Movies.StageInsertAsync(proposed);
        return ServiceResult<MovieDTO>.SuccessAfterSave(afterSave);
    }

    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request)
    {
        var current = await GetMovieByIdAsync(id);
        if (current is null) return MissingMovie();
        var proposed = new MovieDTO
        {
            Id = id,
            Title = request.Title,
            Year = request.Year,
            Duration = request.Duration,
            Country = request.Country,
            GenreId = request.GenreId,
            Genre = request.Genre,
            Synopsis = request.Synopsis,
            LanguageId = request.LanguageId,
            BudgetAmount = request.BudgetAmount,
            CurrencyId = request.CurrencyId,
            Actors = current.Actors,
            Reviews = current.Reviews
        };
        var error = await ValidateAsync(proposed, current);
        if (error is not null) return error;
        await unitOfWork.Movies.StageUpdateAsync(proposed);
        return ServiceResult<MovieDTO>.Success(proposed);
    }

    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, JsonPatchDocument<MovieDTO> patchDocument)
    {
        var current = await GetMovieByIdAsync(id);
        if (current is null) return MissingMovie();
        var proposed = current.Copy();
        var patchError = ApplyPatch(patchDocument, proposed);
        if (patchError is not null) return patchError;

        // A changed ID replaces the old display name unless both were explicitly supplied.
        if (proposed.GenreId != current.GenreId &&
            !patchDocument.Operations.Any(op => string.Equals(op.path, "/genre", StringComparison.OrdinalIgnoreCase)))
            proposed.Genre = null;
        if (proposed.Genre != current.Genre &&
            !patchDocument.Operations.Any(op => string.Equals(op.path, "/genreid", StringComparison.OrdinalIgnoreCase)))
            proposed.GenreId = null;

        var detailsRequested = patchDocument.Operations.Any(operation =>
            operation.path?.ToLowerInvariant() is "/synopsis" or "/languageid" or "/budgetamount" or "/currencyid");
        var error = await ValidateAsync(proposed, current, detailsRequested: detailsRequested);
        if (error is not null) return error;
        await unitOfWork.Movies.StageUpdateAsync(proposed);
        return ServiceResult<MovieDTO>.Success(proposed);
    }

    private static ServiceResult<MovieDTO>? ApplyPatch(JsonPatchDocument<MovieDTO> document, MovieDTO proposed)
    {
        // Check every operation before changing the copy. Only individual writable fields are allowed.
        foreach (var operation in document.Operations)
        {
            switch (operation.path?.ToLowerInvariant())
            {
                case "/title": case "/year": case "/duration": case "/genreid": case "/genre": case "/country":
                case "/synopsis": case "/languageid": case "/budgetamount": case "/currencyid":
                    break;
                default:
                    return ValidationService.InvalidMovie(ErrorMessages.MovieFieldCannotBePatched);
            }

            if (operation.op != "replace")
                return ValidationService.InvalidMovie(ErrorMessages.PatchMustReplaceField);
        }

        // ApplyTo handles property names and value conversion. ValidateAsync checks the final values.
        string? patchError = null;
        document.ApplyTo(proposed, error => patchError = error.ErrorMessage);
        return patchError is null ? null : ValidationService.InvalidMovie(patchError);
    }

    private async Task<ServiceResult<MovieDTO>?> ValidateAsync(
        MovieDTO proposed, MovieDTO? current, bool creating = false, bool detailsRequested = false)
    {
        var inputError = ValidationService.ValidateFields(proposed);
        if (inputError is not null)
            return ValidationService.InvalidMovie(inputError.ErrorMessage!, inputError.MemberNames.FirstOrDefault());
        if (creating && proposed.Year > 3000)
            return ValidationService.InvalidMovie(ErrorMessages.MovieCreationYearOutOfRange, nameof(proposed.Year));
        if (proposed.GenreId is null && string.IsNullOrWhiteSpace(proposed.Genre))
            return ValidationService.InvalidMovie(ErrorMessages.GenreNameOrIdRequired, nameof(proposed.Genre));

        if (current is null || proposed.GenreId != current.GenreId || proposed.Genre != current.Genre)
        {
            var genre = proposed.GenreId is int genreId
                ? await unitOfWork.Genres.GetGenreAsync(genreId)
                : await unitOfWork.Genres.GetGenreByNameAsync(proposed.Genre!);
            var genreError = ValidationService.ValidateCreateGenre(proposed, genre);
            if (genreError is not null) return genreError;
            proposed.GenreId = genre!.Id;
            proposed.Genre = genre.Name;
        }
        if (current is null || proposed.Title != current.Title)
        {
            var titleError = await ValidationService.ValidateUniqueTitleAsync(unitOfWork.Movies, proposed.Title, current?.Id);
            if (titleError is not null) return titleError;
        }
        var settings = await unitOfWork.GetBusinessRuleSettingsAsync();
        var castError = ValidationService.ValidateCastLimit(proposed, settings);
        if (castError is not null) return castError;

        if (detailsRequested || proposed.Synopsis is not null || proposed.LanguageId is not null ||
            proposed.BudgetAmount is not null || proposed.CurrencyId is not null)
        {
            var detailsError = ValidationService.ValidateDetailFields(proposed, settings);
            if (detailsError is not null) return detailsError;
            if (current is null || proposed.LanguageId != current.LanguageId)
            {
                var language = await unitOfWork.Movies.GetLanguageAsync(proposed.LanguageId!.Value);
                if (language is null) return ValidationService.InvalidMovie(ErrorMessages.LanguageNotFound, nameof(proposed.LanguageId));
                proposed.Language = language.Name;
            }
            else proposed.Language = current!.Language;
            if (current is null || proposed.CurrencyId != current.CurrencyId)
            {
                var currency = await unitOfWork.Movies.GetCurrencyAsync(proposed.CurrencyId!.Value);
                if (currency is null) return ValidationService.InvalidMovie(ErrorMessages.CurrencyNotFound, nameof(proposed.CurrencyId));
                proposed.Currency = currency.Name;
            }
            else proposed.Currency = current!.Currency;
            return ValidationService.ValidateBudgetLimit(proposed, settings);
        }
        return null;
    }

    private static ServiceResult<MovieDTO> MissingMovie() =>
        ServiceResult<MovieDTO>.Failure(ServiceError.NotFound, ErrorMessages.MovieNotFound);

    [UnitOfWork]
    public Task<bool> DeleteMovieAsync(int id) => unitOfWork.Movies.StageDeleteAsync(id);
}
