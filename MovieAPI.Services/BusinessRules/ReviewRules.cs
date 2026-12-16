using System.Collections.Immutable;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Core.Snapshots;

namespace MovieAPI.Services.BusinessRules;

// BR-003 start
/// <summary>Decide which movies need reconciliation and how many of their newest reviews remain active.</summary>
public static class ReviewRules
{
    internal static readonly RuleInput<bool> RequiresFullRefresh =
        new(["BR-003"], f => f.Settings.MaxReviewsPerMovie.HasValue || f.Settings.MaxReviewsPerOlderMovie.HasValue ||
            f.Settings.OlderMovieAgeThreshold.HasValue);

    internal static readonly RuleInput<ImmutableArray<int>> MoviesWithChangedYear =
        new(["BR-003"], f => ChangedYears(f.ReleaseYears, f.Added.For<MovieMetadata>()));

    internal static readonly RuleInput<ImmutableHashSet<int>> AddedReviews =
        new(["BR-003"], f => f.Added.For<Review>());

    internal static readonly RuleInput<ImmutableHashSet<int>> DeletedReviews =
        new(["BR-003"], f => f.Deleted.For<Review>());

    internal static readonly RuleInput<ImmutableArray<ReviewEdit>> ReviewsForRefresh =
        new(["BR-003"], f => AffectedReviews(f.Reviews, f.Deleted.For<Review>()));

    private static ImmutableArray<int> ChangedYears(ImmutableArray<YearEdit> years, ImmutableHashSet<int> added) =>
        [.. years.Where(y => !added.Contains(y.MovieId)).Select(y => y.MovieId)];

    private static ImmutableArray<ReviewEdit> AffectedReviews(ImmutableArray<ReviewEdit> reviews, ImmutableHashSet<int> deleted) =>
        [.. reviews.Where(r => deleted.Contains(r.ReviewId) || r.MovieId.HasValue ||
            r.Archived.HasValue || r.CreationTimeChanged)];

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
    internal static ReviewRefreshPlan Plan(ValidationPlan changes, IEnumerable<ReviewChangeSnapshot> reviews)
    {
        var plan = new ReviewRefreshPlan { AllMovies = changes.RefreshAllReviews };
        plan.MovieIds.UnionWith(changes.MoviesWithChangedYear);
        foreach (var review in reviews)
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
