using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Contracts.Validation;
using MovieAPI.Services.BusinessRules;
using MovieAPI.Services.Validation;

namespace MovieAPI.Services;

/// <summary>Resolves movie references and stages metadata and detail changes through the movie repository.</summary>
/// <remarks>
/// POST can create a movie with or without details. For an existing film, PUT replaces metadata and
/// the details route adds, replaces or removes details. PATCH can edit both parts together when details exist.
/// The service checks the proposed values before staging them. The unit of work then checks the result
/// against related rows, including cast members the client never submitted.
/// </remarks>
internal sealed class MovieService(IUnitOfwork unitOfWork, TimeProvider clock) : IMovieService
{
    /// <summary>Pass filters and paging to one query so the total describes all matches before a page is selected.</summary>
    public Task<PagedResult<MovieSummaryDTO>> GetMoviesAsync(string? genre = null, int? year = null,
        string? actor = null, string? title = null, PagingParameters? paging = null) =>
        unitOfWork.Movies.GetFilteredAsync(genre, year, actor, title, paging ?? new PagingParameters());

    /// <summary>Load the current active reviews with the movie so the response can flag an exceeded limit without a separate count.</summary>
    public async Task<MovieDTO?> GetMovieByIdAsync(int id)
    {
        var movie = await unitOfWork.Movies.GetDetailsAsync(id);
        if (movie is not null) await SetReviewLimitNoticeAsync(movie, movie.Reviews.Count);
        return movie;
    }

    /// <summary>Warn about excess active reviews without changing their visibility during a read.</summary>
    /// <remarks>
    /// A calendar change can move a movie into a lower limit before the scheduled refresh runs.
    /// An empty review list cannot exceed the limit, so it needs no settings lookup.
    /// </remarks>
    private async Task SetReviewLimitNoticeAsync(MovieDTO movie, int count)
    {
        if (count == 0) return;
        var settings = await unitOfWork.GetBusinessRuleSettingsAsync();
        var limit = settings.GetReviewLimit(movie.Year, clock.GetUtcNow().Year);
        movie.ReviewLimitNotice = count > limit
            ? ErrorMessages.ReviewLimitExceeded(count, limit)
            : null;
    }

    /// <summary>Both v2 lookup variants include the cast. Sharing the lookup keeps reviews and limit notices consistent as well.</summary>
    public Task<MovieDTO?> GetMovieWithActorsAsync(int id) => GetMovieByIdAsync(id);

    /// <summary>Confirm the parent movie exists, then validate the details before staging a budget.</summary>
    /// <remarks>
    /// A successful result carries a creation flag so the controller can return 201 for new details
    /// and 204 for a replacement. A false flag still represents a write that the interceptor must save.
    /// </remarks>
    [UnitOfWork]
    public async Task<ServiceResult<bool>> PutMovieDetailsAsync(int id, MovieDetailsUpdateDTO request)
    {
        if (!await unitOfWork.Movies.AnyAsync(id))
            return ServiceResult<bool>.NotFound(ErrorMessages.MovieNotFound);

        var errors = ValidationService.ValidateInput(request);
        if (BudgetValidation.ValidateAmount(request.BudgetAmount) is { } amount) errors.Add(amount);
        if (errors.Count != 0) return ServiceResult<bool>.InvalidInput(errors);

        var created = await unitOfWork.Movies.StagePutDetailsAsync(id,
            new MovieDetailsWrite(request.Synopsis, request.LanguageId, request.BudgetAmount, request.CurrencyId));
        return ServiceResult<bool>.Success(created);
    }

    /// <summary>Use an explicit operation for removal so omitting details from a metadata update cannot erase them.</summary>
    [UnitOfWork]
    public async Task<ServiceResult<bool>> DeleteMovieDetailsAsync(int id) =>
        await unitOfWork.Movies.StageDeleteDetailsAsync(id)
            ? ServiceResult<bool>.Success(true)
            : ServiceResult<bool>.NotFound(ErrorMessages.MovieDetailsNotFound);

    /// <summary>Check creation-specific constraints before copying the input to the common movie representation.</summary>
    /// <remarks>
    /// Direct service calls bypass MVC validation. Checking the creation DTO here preserves its stricter
    /// year limit. The caller can omit all four detail fields or supply the complete group in the same write.
    /// </remarks>
    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> CreateMovieAsync(MovieCreateDTO request)
    {
        var proposed = new MovieDTO
        {
            Title = request.Title!,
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
        var errors = await PrepareMovieAsync(proposed, ValidationService.ValidateInput(request));
        if (errors.Count != 0) return ServiceResult<MovieDTO>.InvalidInput(errors);
        var assignedId = unitOfWork.Movies.StageInsert(proposed);
        return ServiceResult<MovieDTO>.SuccessAfterSave(() =>
        {
            proposed.Id = assignedId();
            return proposed;
        });
    }

    /// <summary>Replace metadata on a copy of the current film and keep the original for comparison.</summary>
    /// <remarks>
    /// Omitting country clears it. Details remain untouched, but an existing budget can still rule out
    /// a change to Documentary. Keeping the original year and active review count lets the service report
    /// the effect of a year correction after saving.
    /// </remarks>
    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> UpdateMovieAsync(int id, MovieUpdateDTO request)
    {
        var current = await unitOfWork.Movies.GetSummaryAsync(id);
        if (current is null) return MissingMovie();
        var proposed = current.Copy();
        proposed.Title = request.Title!;
        proposed.Year = request.Year;
        proposed.Duration = request.Duration;
        proposed.Country = request.Country;
        proposed.GenreId = request.GenreId;
        proposed.Genre = request.Genre;
        return await PrepareAndStageUpdateAsync(proposed, current, includeRelatedData: false);
    }

    /// <summary>MovieService applies typed replacements to a copy, resolves references and stages the edits through the movie repository.</summary>
    /// <remarks>A missing movie (404) or invalid patch (400) returns early. Working on a copy means a bad final operation cannot leave earlier edits on a tracked movie.</remarks>
    [UnitOfWork]
    public async Task<ServiceResult<MovieDTO>> PatchMovieAsync(int id, MoviePatch patch)
    {
        var current = await unitOfWork.Movies.GetSummaryAsync(id);
        if (current is null) return MissingMovie();
        if (patch.ChangesDetails && !MovieDetailsValidation.HasDetails(current))
            return ServiceResult<MovieDTO>.Failure(ServiceError.Validation, "This movie has no details yet.", "Details");
        if (patch.InputError is { } error) return ServiceResult<MovieDTO>.Failure(ServiceError.Validation, error);

        var proposed = current.Copy();
        if (patch.Title != null) proposed.Title = patch.Title.Value;
        if (patch.Year != null) proposed.Year = patch.Year.Value;
        if (patch.Duration != null) proposed.Duration = patch.Duration.Value;
        if (patch.Country != null) proposed.Country = patch.Country.Value;
        if (patch.Synopsis != null) proposed.Synopsis = patch.Synopsis.Value;
        if (patch.LanguageId != null) proposed.LanguageId = patch.LanguageId.Value;
        if (patch.CurrencyId != null) proposed.CurrencyId = patch.CurrencyId.Value;
        if (patch.BudgetAmount != null) proposed.BudgetAmount = patch.BudgetAmount.Value;

        // A changed genre invalidates its old counterpart unless both were supplied.
        if (patch.Genre != null) proposed.Genre = patch.Genre.Value;
        if (patch.GenreId != null) proposed.GenreId = patch.GenreId.Value;
        if (patch.Genre == null && proposed.GenreId != current.GenreId) proposed.Genre = null;
        if (patch.GenreId == null && proposed.Genre != current.Genre) proposed.GenreId = null;
        return await PrepareAndStageUpdateAsync(proposed, current, includeRelatedData: true, detailsRequested: patch.ChangesDetails);
    }

    /// <summary>Run PUT and PATCH through the same checks once each has assembled its proposed movie.</summary>
    /// <remarks>
    /// Only PATCH returns cast and review lists. Load them after validation and review refresh.
    /// PUT needs only a count for the notice. A year change also needs the count before refresh.
    /// </remarks>
    private async Task<ServiceResult<MovieDTO>> PrepareAndStageUpdateAsync(
        MovieDTO proposed, MovieDTO current, bool includeRelatedData, bool detailsRequested = false)
    {
        var errors = await PrepareMovieAsync(proposed, ValidationService.ValidateInput(proposed), current, detailsRequested);
        if (errors.Count != 0) return ServiceResult<MovieDTO>.InvalidInput(errors);
        int? before = proposed.Year != current.Year ? await unitOfWork.Movies.CountActiveReviewsAsync(current.Id) : null;
        await unitOfWork.Movies.StageUpdateAsync(proposed, updateDetails: detailsRequested);
        return ServiceResult<MovieDTO>.SuccessAfterSave(async _ =>
        {
            if (includeRelatedData) await unitOfWork.Movies.LoadRelatedDataAsync([proposed]);
            var count = includeRelatedData ? proposed.Reviews.Count : await unitOfWork.Movies.CountActiveReviewsAsync(proposed.Id);
            if (before is int previous)
            {
                var change = count - previous;
                proposed.ReviewLimitNotice = change switch
                {
                    < 0 => ErrorMessages.ReviewsArchived(-change, count),
                    > 0 => ErrorMessages.ReviewsRestored(change, count),
                    _ => null
                };
            }
            else await SetReviewLimitNoticeAsync(proposed, count);
            return proposed;
        });
    }

    /// <summary>Resolve the proposed genre and validate the optional detail fields as one group.</summary>
    /// <remarks>
    /// The service reuses display names when the language or currency ID stays the same. A change to
    /// either ID requires a lookup. Tracking whether the patch targeted details makes an attempt to
    /// clear every field distinguishable from a request that omitted details entirely.
    /// </remarks>
    private async Task<List<ValidationError>> PrepareMovieAsync(
        MovieDTO proposed, List<ValidationError> errors, MovieDTO? current = null, bool detailsRequested = false)
    {
        if (GenreValidation.ValidateSelection(proposed) is { } selection) errors.Add(selection);
        var checkDetails = detailsRequested || (current is null && MovieDetailsValidation.HasDetails(proposed));
        if (checkDetails) errors.AddRange(MovieDetailsValidation.ValidateDetails(proposed));
        if (errors.Count != 0) return errors;

        // BR-011 start

        if (current is null || proposed.GenreId != current.GenreId || proposed.Genre != current.Genre)
        {
            var genre = proposed.GenreId is int genreId
                ? await unitOfWork.Genres.GetGenreAsync(genreId)
                : await unitOfWork.Genres.GetGenreByNameAsync(proposed.Genre!);
            if (GenreRules.ValidateGenre(proposed.GenreId, proposed.Genre, genre) is { } genreError) errors.Add(genreError);
            else if (genre is not null)
            {
                proposed.GenreId = genre.Id;
                proposed.Genre = genre.Name;
            }
        }
        // BR-011 finish

        if (!checkDetails) return errors;

        if (current is null || proposed.LanguageId != current.LanguageId)
        {
            var language = await unitOfWork.Movies.GetLanguageAsync(proposed.LanguageId!.Value);
            if (language is null) errors.Add(new(ErrorMessages.LanguageNotFound, nameof(proposed.LanguageId)));
            else proposed.Language = language.Name;
        }
        if (current is null || proposed.CurrencyId != current.CurrencyId)
        {
            var currency = await unitOfWork.Movies.GetCurrencyAsync(proposed.CurrencyId!.Value);
            if (currency is null) errors.Add(new(ErrorMessages.CurrencyNotFound, nameof(proposed.CurrencyId)));
            else proposed.Currency = currency.Name;
        }
        return errors;
    }

    private static ServiceResult<MovieDTO> MissingMovie() =>
        ServiceResult<MovieDTO>.NotFound(ErrorMessages.MovieNotFound);

    /// <summary>Use the repository's deletion result to skip saving when the movie is already absent.</summary>
    [UnitOfWork]
    public async Task<ServiceResult<bool>> DeleteMovieAsync(int id) =>
        await unitOfWork.Movies.StageDeleteAsync(id)
            ? ServiceResult<bool>.Success(true)
            : ServiceResult<bool>.NotFound(ErrorMessages.MovieNotFound);
}
