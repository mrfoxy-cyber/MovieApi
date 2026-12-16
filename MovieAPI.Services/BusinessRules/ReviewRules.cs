using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Errors;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

// BR-003 start
/// <summary>Decide which movies need reconciliation and how many of their newest reviews remain active.</summary>
public static class ReviewRules
{
    internal static ReviewSchedule GetSchedule(BusinessRuleSettings settings, bool scheduled) =>
        new(!scheduled || settings.AutomaticReviewRefreshEnabled,
            TimeSpan.FromMinutes(settings.ReviewRefreshIntervalMinutes));

    internal static void ValidateRating(Rating rating)
    {
        if (!Enum.IsDefined(rating))
            throw new BusinessRuleValidationException(ErrorMessages.RatingOutOfRange, nameof(Review.Rating));
    }

    // At exactly the configured age the general limit still applies.
    public static int GetReviewLimit(this BusinessRuleSettings settings, int releaseYear, int currentYear) =>
        releaseYear < currentYear - settings.OlderMovieAgeThreshold
            ? settings.MaxReviewsPerOlderMovie
            : settings.MaxReviewsPerMovie;

    internal static ReviewRefreshPlan Plan(PendingChanges changes)
    {
        var plan = new ReviewRefreshPlan { AllMovies = changes.ReviewLimitsChanged };
        plan.MovieIds.UnionWith(changes.MoviesWithChangedYear);
        foreach (var review in changes.Reviews)
        {
            if (review.PreviousMovieId is int source) plan.MovieIds.Add(source);
            if (review.MovieId is not int destination) continue;
            plan.MovieIds.Add(destination);

            // A new review may displace the oldest active review. Transfers and reactivations cannot.
            if (review.PreviousMovieId.HasValue &&
                (review.PreviousMovieId != destination || (review.WasArchived && !review.IsArchived)))
                plan.ProtectedMovies.Add(destination);
        }
        return plan;
    }

    internal static void ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives)
    {
        if (moviesWithNewArchives.Any(plan.ProtectedMovies.Contains))
            throw new BusinessRuleConflictException("The movie has reached its review limit.");
    }
}
// BR-003 finish
