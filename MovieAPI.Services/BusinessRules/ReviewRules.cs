using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Models;

namespace MovieAPI.Services.BusinessRules;

// BR-003 start
/// <summary>Decide which movies need reconciliation and how many of their newest reviews remain active.</summary>
public static class ReviewRules
{
    internal static ReviewSchedule GetSchedule(BusinessRuleSettings settings, bool scheduled) =>
        new(!scheduled || settings.AutomaticReviewRefreshEnabled,
            TimeSpan.FromMinutes(settings.ReviewRefreshIntervalMinutes));

    /// <summary>Use the general limit through the configured age threshold. Above it, use the independent older movie limit.</summary>
    /// <remarks>The caller supplies the current UTC year. A film released in 2005 qualifies for the older limit in 2026 with a threshold of 20. A 2006 film still uses the general limit.</remarks>
    public static int GetReviewLimit(this BusinessRuleSettings settings, int releaseYear, int currentYear) =>
        releaseYear < currentYear - settings.OlderMovieAgeThreshold
            ? settings.MaxReviewsPerOlderMovie
            : settings.MaxReviewsPerMovie;

    /// <summary>Refresh both ends of a move, movies with changed release years and movies with review edits. A change to either limit or the age threshold affects all reviewed movies.</summary>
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

    /// <summary>Reject a transfer or manual reactivation if the refresh archives any review at the destination. A new review can displace an older one.</summary>
    internal static ConflictError? ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives)
    {
        if (moviesWithNewArchives.Any(plan.ProtectedMovies.Contains))
            return new ConflictError("The movie has reached its review limit.");
        return null;
    }
}
// BR-003 finish
