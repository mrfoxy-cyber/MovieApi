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

    public async Task<MovieDTO?> GetMovieByIdAsync(int id)
    {
        var movie = await unitOfWork.Movies.GetDetailsAsync(id);
        if (movie is not null) await SetReviewLimitNoticeAsync(movie);
        return movie;
    }

    private async Task SetReviewLimitNoticeAsync(MovieDTO movie)
    {
        if (movie.Reviews.Count == 0) return;
        var settings = await unitOfWork.GetBusinessRuleSettingsAsync();
        var limit = settings.GetReviewLimit(movie.Year, DateTime.UtcNow.Year);
        movie.ReviewLimitNotice = movie.Reviews.Count > limit
            ? ErrorMessages.ReviewLimitExceeded(movie.Reviews.Count, limit)
            : null;
    }

    public Task<MovieDTO?> GetMovieWithActorsAsync(int id) => GetMovieByIdAsync(id);

    public async Task<MovieDetailDTO?> GetMovieDetailsAsync(int id)
    {
        var movie = await GetMovieByIdAsync(id);
        return movie is null ? null : MovieDetailDTO.From(movie);
    }

    [UnitOfWork]
    public async Task<ServiceResult<bool>> PutMovieDetailsAsync(int id, MovieDetailsUpdateDTO request)
    {
        var inputError = ValidationService.ValidateInput<bool>(request);
        if (inputError is not null) return inputError;
        if (MovieFieldRules.BudgetAmountError(request.BudgetAmount) is { } error)
            return ServiceResult<bool>.Failure(ServiceError.Validation, error, nameof(request.BudgetAmount));
        if (!await unitOfWork.Movies.AnyAsync(id))
            return ServiceResult<bool>.Failure(ServiceError.NotFound, ErrorMessages.MovieNotFound);

        var created = await unitOfWork.Movies.StagePutDetailsAsync(id, request);
        return ServiceResult<bool>.Success(created);
    }

    [UnitOfWork]
    public Task<bool> DeleteMovieDetailsAsync(int id) => unitOfWork.Movies.StageDeleteDetailsAsync(id);

    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateDTO request)
    {
        // Direct service callers also get the creation-specific DTO checks.
        var inputError = ValidationService.ValidateInput<MovieDTO>(request);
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
        var current = await unitOfWork.Movies.GetDetailsAsync(id);
        if (current is null) return MissingMovie();
        // A year correction can change which reviews remain active.
        var proposed = current.Copy();
        proposed.Title = request.Title;
        proposed.Year = request.Year;
        proposed.Duration = request.Duration;
        proposed.Country = request.Country;
        proposed.GenreId = request.GenreId;
        proposed.Genre = request.Genre;
        return await PrepareAndStageUpdateAsync(proposed, current);
    }

    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, JsonPatchDocument<MovieDTO> patchDocument)
    {
        var current = await unitOfWork.Movies.GetDetailsAsync(id);
        if (current is null) return MissingMovie();
        var proposed = current.Copy();
        var patchError = ApplyPatch(patchDocument, proposed, out var detailsRequested);
        if (patchError is not null) return patchError;

        return await PrepareAndStageUpdateAsync(proposed, current, detailsRequested);
    }

    private async Task<ServiceResult<MovieDTO>> PrepareAndStageUpdateAsync(
        MovieDTO proposed, MovieDTO current, bool detailsRequested = false)
    {
        var inputError = ValidationService.ValidateInput<MovieDTO>(proposed);
        if (inputError is not null) return inputError;

        var error = await PrepareMovieAsync(proposed, current, detailsRequested);
        if (error is not null) return error;
        await unitOfWork.Movies.StageUpdateAsync(proposed, updateDetails: detailsRequested);
        if (proposed.Year != current.Year && current.Reviews.Count > 0)
        {
            // A year change can archive or restore reviews. Read the resulting active list.
            return ServiceResult<MovieDTO>.SuccessAfterSave(async _ =>
            {
                var saved = await unitOfWork.Movies.GetDetailsAsync(proposed.Id)
                    ?? throw new InvalidOperationException(ErrorMessages.MovieDisappearedDuringTransaction);
                var change = saved.Reviews.Count - current.Reviews.Count;
                saved.ReviewLimitNotice = change switch
                {
                    < 0 => ErrorMessages.ReviewsArchived(-change, saved.Reviews.Count),
                    > 0 => ErrorMessages.ReviewsRestored(change, saved.Reviews.Count),
                    _ => null
                };
                return saved;
            });
        }
        await SetReviewLimitNoticeAsync(proposed);
        return ServiceResult<MovieDTO>.Success(proposed);
    }

    private static ServiceResult<MovieDTO>? ApplyPatch(
        JsonPatchDocument<MovieDTO> document, MovieDTO proposed, out bool detailsRequested)
    {
        detailsRequested = false;
        var genreSupplied = false;
        var genreIdSupplied = false;

        // Keep the original paths for the response. Apply both path formats in the supplied order.
        var normalized = new JsonPatchDocument<MovieDTO>([], document.SerializerOptions);
        foreach (var operation in document.Operations)
        {
            var path = operation.path;
            switch (path?.ToLowerInvariant())
            {
                case "/title": case "/year": case "/duration": case "/country":
                case "/movie/title": case "/movie/year": case "/movie/duration": case "/movie/country":
                    break;
                case "/genre": case "/movie/genre":
                    genreSupplied = true;
                    break;
                case "/genreid": case "/movie/genreid":
                    genreIdSupplied = true;
                    break;
                case "/synopsis": case "/languageid": case "/budgetamount": case "/currencyid":
                case "/details/synopsis": case "/details/languageid": case "/details/budgetamount": case "/details/currencyid":
                    detailsRequested = true;
                    break;
                default:
                    return ValidationService.InvalidMovie(ErrorMessages.MovieFieldCannotBePatched);
            }

            if (operation.op != "replace")
                return ValidationService.InvalidMovie(ErrorMessages.PatchMustReplaceField);

            var field = path[path.LastIndexOf('/')..];
            normalized.Operations.Add(new(operation.op, field, operation.from, operation.value));
        }

        // Check the original copy before either path format can populate its nullable fields.
        if (detailsRequested && !MovieFieldRules.HasDetails(proposed))
            return ValidationService.InvalidMovie(ErrorMessages.PatchRequiresMovieDetails(proposed.Id),
                nameof(MovieDetailDTO.Details));

        var originalGenre = proposed.Genre;
        var originalGenreId = proposed.GenreId;
        string? patchError = null;
        normalized.ApplyTo(proposed, error => patchError = error.ErrorMessage);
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
