using System.Collections.Immutable;
using System.Linq.Expressions;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Core.Snapshots;

namespace MovieAPI.Services.BusinessRules;

/// <summary>Validate the final state of one save and plan the review refresh before the transaction commits.</summary>
/// <remarks>All inputs are plain values. The same rules apply to service calls and standalone unit of work saves.</remarks>
public sealed class BusinessRuleValidator : IBusinessRuleValidator
{
    // BR-011 start
    private static readonly RuleInput<ImmutableArray<ReferenceEdit>> ReferencesToCheck =
        new(["BR-011"], f => f.References);
    // BR-011 finish

    // Keeping the initializer inspectable lets the build check exactly which inputs the planner uses.
    internal static readonly Expression<Func<ChangeFrontier, ValidationPlan>> Plan = changes => new ValidationPlan(changes)
    {
        References = ReferencesToCheck.Evaluate(changes),
        Relationships = new RelationshipPlan
        {
            Titles = MovieRules.WrittenTitles.Evaluate(changes),
            DeletedMovies = MovieRules.DeletedMovies.Evaluate(changes),
            Details = MovieDetailsRules.OwnershipLinks.Evaluate(changes),
            DeletedDetails = MovieDetailsRules.DeletedDetails.Evaluate(changes),
            Membership = ActorRules.MembershipChecks.Evaluate(changes),
            AddedCredits = ActorRules.AddedCredits.Evaluate(changes),
            RemovedCredits = ActorRules.RemovedCredits.Evaluate(changes),
            DeletedActors = ActorRules.DeletedActors.Evaluate(changes),
            Genres = GenreRules.Assignments.Evaluate(changes),
            DeletedGenres = GenreRules.DeletedGenres.Evaluate(changes)
        },
        Amounts = BudgetRules.AmountsToCheck.Evaluate(changes),
        MinimumBudget = BudgetRules.ProposedMinimum.Evaluate(changes),
        Reviews = ReviewRules.ReviewsForRefresh.Evaluate(changes),
        AddedReviews = ReviewRules.AddedReviews.Evaluate(changes),
        DeletedReviews = ReviewRules.DeletedReviews.Evaluate(changes),
        MoviesWithChangedYear = ReviewRules.MoviesWithChangedYear.Evaluate(changes),
        RefreshAllReviews = ReviewRules.RequiresFullRefresh.Evaluate(changes),
        Limits = new MovieLimitPlan
        {
            ExceedsCastLimit = ActorRules.ExceedsCastLimit,
            ExceedsBudgetLimit = BudgetRules.ExceedsBudgetLimit,
            AllCasts = ActorRules.CastLimitChanged.Evaluate(changes),
            AllBudgets = BudgetRules.BudgetLimitChanged.Evaluate(changes),
            MovieIds = GenreRules.MoviesChangingGenre.Evaluate(changes),
            GenreIds = GenreRules.RenamedDocumentaries.Evaluate(changes),
            IncreasedCasts = ActorRules.IncreasedCasts.Evaluate(changes),
            DetailsIds = BudgetRules.ChangedDetails.Evaluate(changes),
            BudgetIds = BudgetRules.ChangedBudgets.Evaluate(changes),
            CurrencyIds = BudgetRules.RenamedCurrencies.Evaluate(changes),
            AddedGenres = GenreRules.AddedGenres.Evaluate(changes),
            AddedCurrencies = BudgetRules.AddedCurrencies.Evaluate(changes)
        }
    };

    private static readonly Func<ChangeFrontier, ValidationPlan> BuildPlan = Plan.Compile();

    /// <summary>Decide which checks need stored facts. New movies get their cast and budget through their own edits.</summary>
    public ValidationPlan PlanValidation(ChangeFrontier changes) => BuildPlan(changes);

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
