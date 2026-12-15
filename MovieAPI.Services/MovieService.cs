using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Pagination;
using MovieAPI.Core.ServiceResults;
using MovieAPI.Core.Validation;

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
        // Direct service callers also get the creation-specific DTO checks.
        var inputError = ValidationService.ValidateMovieInput(request);
        if (inputError is not null) return inputError;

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
        var error = await PrepareMovieAsync(proposed);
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
        return await PrepareAndStageUpdateAsync(proposed, current);
    }

    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, JsonPatchDocument<MovieDTO> patchDocument)
    {
        var current = await GetMovieByIdAsync(id);
        if (current is null) return MissingMovie();
        var proposed = current.Copy();
        var patchError = ApplyPatch(patchDocument, proposed, out var detailsRequested);
        if (patchError is not null) return patchError;

        return await PrepareAndStageUpdateAsync(proposed, current, detailsRequested);
    }

    private async Task<ServiceResult<MovieDTO>> PrepareAndStageUpdateAsync(
        MovieDTO proposed, MovieDTO current, bool detailsRequested = false)
    {
        var inputError = ValidationService.ValidateMovieInput(proposed);
        if (inputError is not null) return inputError;

        var error = await PrepareMovieAsync(proposed, current, detailsRequested);
        if (error is not null) return error;
        await unitOfWork.Movies.StageUpdateAsync(proposed);
        return ServiceResult<MovieDTO>.Success(proposed);
    }

    private static ServiceResult<MovieDTO>? ApplyPatch(
        JsonPatchDocument<MovieDTO> document, MovieDTO proposed, out bool detailsRequested)
    {
        detailsRequested = false;
        var genreSupplied = false;
        var genreIdSupplied = false;

        // Check every operation before changing the copy. Only individual writable fields are allowed.
        foreach (var operation in document.Operations)
        {
            switch (operation.path?.ToLowerInvariant())
            {
                case "/title": case "/year": case "/duration": case "/country":
                    break;
                case "/genre":
                    genreSupplied = true;
                    break;
                case "/genreid":
                    genreIdSupplied = true;
                    break;
                case "/synopsis": case "/languageid": case "/budgetamount": case "/currencyid":
                    detailsRequested = true;
                    break;
                default:
                    return ValidationService.InvalidMovie(ErrorMessages.MovieFieldCannotBePatched);
            }

            if (operation.op != "replace")
                return ValidationService.InvalidMovie(ErrorMessages.PatchMustReplaceField);
        }

        var originalGenre = proposed.Genre;
        var originalGenreId = proposed.GenreId;
        string? patchError = null;
        document.ApplyTo(proposed, error => patchError = error.ErrorMessage);
        if (patchError is not null) return ValidationService.InvalidMovie(patchError);

        // Discard the old counterpart only when the patch changed one side of the pair.
        if (!genreSupplied && proposed.GenreId != originalGenreId) proposed.Genre = null;
        if (!genreIdSupplied && proposed.Genre != originalGenre) proposed.GenreId = null;
        return null;
    }

    private async Task<ServiceResult<MovieDTO>?> PrepareMovieAsync(
        MovieDTO proposed, MovieDTO? current = null, bool detailsRequested = false)
    {
        // BR-011 start
        if (proposed.GenreId is null && string.IsNullOrWhiteSpace(proposed.Genre))
            return ValidationService.InvalidMovie(ErrorMessages.GenreNameOrIdRequired, nameof(proposed.Genre));

        if (current is null || proposed.GenreId != current.GenreId || proposed.Genre != current.Genre)
        {
            var genre = proposed.GenreId is int genreId
                ? await unitOfWork.Genres.GetGenreAsync(genreId)
                : await unitOfWork.Genres.GetGenreByNameAsync(proposed.Genre!);
            var genreError = ValidationService.ValidateGenre(proposed, genre);
            if (genreError is not null) return genreError;
            proposed.GenreId = genre!.Id;
            proposed.Genre = genre.Name;
        }
        // BR-011 finish

        // A PATCH that explicitly clears every detail still needs a field error.
        if (!detailsRequested && !MovieFieldRules.HasDetails(proposed)) return null;
        if (MovieFieldRules.ValidateDetails(proposed) is { } error)
            return ValidationService.InvalidMovie(error.Message, error.Field);

        // Resolve display names only for changed IDs. BeforeSaveAsync checks the stored relationships.
        if (current is not null && proposed.LanguageId == current.LanguageId)
            proposed.Language = current.Language;
        else
        {
            var language = await unitOfWork.Movies.GetLanguageAsync(proposed.LanguageId!.Value);
            if (language is null)
                return ValidationService.InvalidMovie(ErrorMessages.LanguageNotFound, nameof(proposed.LanguageId));
            proposed.Language = language.Name;
        }

        if (current is not null && proposed.CurrencyId == current.CurrencyId)
            proposed.Currency = current.Currency;
        else
        {
            var currency = await unitOfWork.Movies.GetCurrencyAsync(proposed.CurrencyId!.Value);
            if (currency is null)
                return ValidationService.InvalidMovie(ErrorMessages.CurrencyNotFound, nameof(proposed.CurrencyId));
            proposed.Currency = currency.Name;
        }
        return null;
    }

    private static ServiceResult<MovieDTO> MissingMovie() =>
        ServiceResult<MovieDTO>.Failure(ServiceError.NotFound, ErrorMessages.MovieNotFound);

    [UnitOfWork]
    public Task<bool> DeleteMovieAsync(int id) => unitOfWork.Movies.StageDeleteAsync(id);
}
