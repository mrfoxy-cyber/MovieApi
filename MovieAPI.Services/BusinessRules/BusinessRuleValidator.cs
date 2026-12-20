using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;
using MovieAPI.Core.Snapshots;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Validate the final state of one save and plan the review refresh before the transaction commits.</summary>
/// <remarks>All inputs are plain values. The same rules apply to service calls and standalone unit of work saves.</remarks>
public sealed class BusinessRuleValidator : IBusinessRuleValidator
{
    /// <summary>Decide which checks need stored facts. New movies get their cast and budget through their own edits.</summary>
    public ValidationPlan PlanValidation(ChangeFrontier changes)
    {
        var addedMovies = changes.Added.For<MovieMetadata>();
        var deletedReviews = changes.Deleted.For<Review>();
        return new ValidationPlan(changes)
        {
            References = changes.References,
            ViewingCountries = changes.ViewingCountries,
            Relationships = new RelationshipPlan
            {
                Titles = changes.Titles,
                DeletedMovies = changes.Deleted.For<MovieMetadata>(),
                Details = changes.Details,
                DeletedDetails = changes.Deleted.For<MovieDetails>(),
                Membership = ActorRules.MembershipChecks(changes.AddedCredits),
                AddedCredits = changes.AddedCredits,
                RemovedCredits = changes.RemovedCredits,
                DeletedActors = changes.Deleted.For<Actor>(),
                Genres = changes.Genres,
                DeletedGenres = changes.Deleted.For<Genre>()
            },
            Amounts = [.. changes.Budgets.Where(b => b.Amount.HasValue).Select(b => b.Amount!.Value)],
            MinimumBudget = changes.Settings.MinMovieBudget,
            Reviews = ReviewRules.AffectedReviews(changes.Reviews, deletedReviews),
            AddedReviews = changes.Added.For<Review>(),
            DeletedReviews = deletedReviews,
            MoviesWithChangedYear = ReviewRules.ChangedYears(changes.ReleaseYears, addedMovies),
            RefreshAllReviews = ReviewRules.RequiresFullRefresh(changes.Settings),
            Limits = new MovieLimitPlan
            {
                ExceedsCastLimit = ActorRules.ExceedsCastLimit,
                ExceedsBudgetLimit = BudgetRules.ExceedsBudgetLimit,
                AllCasts = changes.Settings.MaxActorsPerDocumentary.HasValue,
                AllBudgets = changes.Settings.MaxDocumentaryBudget.HasValue,
                MovieIds = GenreRules.FindChangedMovies(changes.Genres, addedMovies),
                GenreIds = GenreRules.FindDocumentaryRenames(changes.RenamedGenres),
                IncreasedCasts = ActorRules.FindIncreasedCasts(changes.AddedCredits, changes.RemovedCredits),
                DetailsIds = [.. changes.Details.Select(d => d.DetailsId)],
                BudgetIds = [.. changes.Budgets.Select(b => b.BudgetId)],
                CurrencyIds = changes.RenamedCurrencies,
                AddedGenres = changes.Added.For<Genre>(),
                AddedCurrencies = changes.Added.For<Currencies>()
            }
        };
    }

    public ValidationError? ValidateViewingCountry(string? code) => MovieRules.ValidateViewingCountry(code);

    public ValidationError? ValidateCast(BusinessRuleSettings settings, MovieLimitSnapshot movie,
        bool castIncreased, bool ruleOrGenreChanged) =>
        movie.CastSize is int count ? settings.ValidateCast(movie.Genre, count, castIncreased, ruleOrGenreChanged) : null;

    public ValidationError? ValidateBudget(BusinessRuleSettings settings, MovieLimitSnapshot movie,
        bool ruleOrLookupChanged) => movie.Budget is { } budget
        ? settings.ValidateGenreBudget(movie.Genre, budget.Amount, budget.Currency, ruleOrLookupChanged)
        : null;

    public ReviewSchedule GetReviewSchedule(BusinessRuleSettings settings, bool scheduled) =>
        ReviewRules.GetSchedule(settings, scheduled);

    public int GetReviewLimit(BusinessRuleSettings settings, int releaseYear, int currentYear) =>
        settings.GetReviewLimit(releaseYear, currentYear);

    public ConflictError? ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives) =>
        ReviewRules.ValidateRefresh(plan, moviesWithNewArchives);

    public ReviewRefreshPlan PlanReviewRefresh(ValidationPlan plan, IEnumerable<ReviewChangeSnapshot> reviews) =>
        ReviewRules.Plan(plan, reviews);

    public ValidationError? ValidateMinimumBudget(decimal minimum, decimal amount) =>
        BudgetRules.ValidateMinimumBudget(minimum, amount);

    /// <summary>Report independent conflicts together after all references resolve.</summary>
    public IEnumerable<ValidationError> ValidateRelationships(RelationshipPlan changes, RelationshipFacts stored)
    {
        if (MovieRules.ValidateTitles(changes, stored) is { } title) yield return title;
        if (MovieDetailsRules.ValidateOwnership(changes, stored) is { } details) yield return details;
        if (BudgetRules.ValidateOwnership(changes, stored) is { } budget) yield return budget;
        if (ActorRules.CheckAssignment(stored.CreditExists) is { } credit) yield return credit;
        foreach (var id in changes.DeletedActors)
            if (ActorRules.ValidateDeletion(id, changes, stored) is { } actor) yield return actor;
        foreach (var id in changes.DeletedGenres)
            if (GenreRules.ValidateDeletion(id, changes, stored) is { } genre) yield return genre;
    }

    // BR-011 start
    public ValidationError MissingReference(ReferenceEdit reference)
    {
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
        return new ValidationError(message, reference.Field);
    }
    // BR-011 finish
}
