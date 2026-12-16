using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Validate the final state of one save and plan the review refresh before the transaction commits.</summary>
/// <remarks>All inputs are plain values. The same rules apply to service calls and standalone unit of work saves.</remarks>
public sealed class BusinessRuleValidator : IBusinessRuleValidator
{
    public bool ValidateMovieWrite(IMovieWrite movie, bool updateDetails) =>
        MovieRules.ValidateWrite(movie, updateDetails);

    public bool RequiresBudgetCheck(string genre) => GenreRules.IsDocumentary(genre);

    public ReviewSchedule GetReviewSchedule(BusinessRuleSettings settings, bool scheduled) =>
        ReviewRules.GetSchedule(settings, scheduled);

    public int GetReviewLimit(BusinessRuleSettings settings, int releaseYear, int currentYear) =>
        settings.GetReviewLimit(releaseYear, currentYear);

    public void ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives) =>
        ReviewRules.ValidateRefresh(plan, moviesWithNewArchives);

    public ReviewRefreshPlan Validate(PendingChanges changes)
    {
        foreach (var reference in changes.References) ValidateReference(reference);
        MovieRules.Validate(changes);
        BudgetRules.ValidateOwnership(changes);
        ActorRules.ValidateMembership(changes);
        foreach (var actor in changes.DeletedActors) ActorRules.ValidateDeletion(actor);
        foreach (var genre in changes.DeletedGenres) GenreRules.ValidateDeletion(genre);

        if (changes.WrittenAmounts.Count > 0 || changes.Casts.Count > 0 || changes.Budgets.Count > 0)
        {
            var settings = changes.Settings ?? throw new InvalidOperationException("Missing limits for the pending save.");
            foreach (var amount in changes.WrittenAmounts) settings.ValidateMinimumBudget(amount);
            foreach (var cast in changes.Casts)
                settings.ValidateCast(cast.Genre, cast.StoredCount, cast.Change, cast.RuleOrGenreChanged);
            foreach (var budget in changes.Budgets)
                settings.ValidateGenreBudget(budget.Genre, budget.Amount, budget.Currency, budget.RuleOrLookupChanged);
        }

        return ReviewRules.Plan(changes);
    }

    // BR-011 start
    private static void ValidateReference(ReferenceCheck reference)
    {
        if (reference.RequestedCount == reference.StoredCount) return;
        var message = reference.Field switch
        {
            nameof(MovieMetadata.GenreId) => ErrorMessages.GenreNotFound,
            nameof(MovieDetails.LanguageId) => ErrorMessages.LanguageNotFound,
            nameof(MovieDetails.BudgetId) => ErrorMessages.BudgetNotFound,
            nameof(Budget.CurrencyId) => ErrorMessages.CurrencyNotFound,
            nameof(Review.ReviewerId) => ErrorMessages.ReviewerNotFound,
            "PersonId" => ErrorMessages.PersonNotFound,
            "ActorId" => ErrorMessages.ActorNotFound,
            nameof(Review.MovieId) => ErrorMessages.MovieNotFound,
            _ => throw new ArgumentOutOfRangeException(nameof(reference))
        };
        throw new BusinessRuleValidationException(message, reference.Field);
    }
    // BR-011 finish

    public void ValidateField(FieldWrite field)
    {
        switch (field)
        {
            case TextLength text when text.Length > text.Maximum:
                var message = text.Field == nameof(MovieMetadata.Title)
                    ? string.Format(ErrorMessages.MovieTitleTooLong, text.Field, text.Maximum)
                    : ErrorMessages.TextTooLong(text.Field, text.Maximum);
                throw new BusinessRuleValidationException(message, text.Field);
            case MovieTitle title:
                MovieRules.ValidateTitle(title.Title);
                break;
            case ReleaseYear year:
                MovieRules.ValidateYear(year.Year, year.Creating);
                break;
            case Duration duration:
                MovieRules.ValidateDuration(duration.Seconds);
                break;
            case RequiredText text when string.IsNullOrWhiteSpace(text.Value):
                throw text.Field switch
                {
                    TextField.Name => new BusinessRuleValidationException(ErrorMessages.NameRequired, nameof(Person.Name)),
                    TextField.LastName => new BusinessRuleValidationException(ErrorMessages.LastNameRequired, nameof(Person.LastName)),
                    TextField.GenreName => new BusinessRuleValidationException(ErrorMessages.GenreNameRequired, nameof(Genre.Name)),
                    TextField.Synopsis => new BusinessRuleValidationException(ErrorMessages.SynopsisRequired, nameof(MovieDetails.Synopsis)),
                    _ => new ArgumentOutOfRangeException(nameof(field))
                };
            case BudgetAmount budget when BudgetRules.BudgetAmountError(budget.Amount) is { } error:
                throw new BusinessRuleValidationException(error, nameof(IMovieDetailFields.BudgetAmount));
            case ReviewRating review:
                ReviewRules.ValidateRating(review.Rating);
                break;
        }
    }
}
