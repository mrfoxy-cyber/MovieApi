using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.BusinessRules;

/// <summary>Apply business policy to values collected inside the caller's transaction.</summary>
/// <remarks>Check the combined changes and references before saving,
/// then check the actual archive changes before commit. No method owns a transaction or performs I/O.</remarks>
public interface IBusinessRuleValidator
{
    /// <summary>Return the first rejected policy or null when the proposed save is allowed.</summary>
    ValidationError? Validate(PendingChanges changes);
    /// <summary>Plan review work only after the combined changes have passed validation.</summary>
    ReviewRefreshPlan PlanReviewRefresh(PendingChanges changes);
    bool RequiresBudgetCheck(string genre);
    ReviewSchedule GetReviewSchedule(BusinessRuleSettings settings, bool scheduled);
    int GetReviewLimit(BusinessRuleSettings settings, int releaseYear, int currentYear);
    ConflictError? ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives);
}
