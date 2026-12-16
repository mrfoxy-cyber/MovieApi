using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.BusinessRules;

/// <summary>Apply business policy to values collected inside the caller's transaction.</summary>
/// <remarks>Validate fields before database lookups. Validate the combined changes before saving,
/// then check the actual archive changes before commit. No method owns a transaction or performs I/O.</remarks>
public interface IBusinessRuleValidator
{
    void ValidateField(FieldWrite field);
    bool ValidateMovieWrite(IMovieWrite movie, bool updateDetails);
    ReviewRefreshPlan Validate(PendingChanges changes);
    bool RequiresBudgetCheck(string genre);
    ReviewSchedule GetReviewSchedule(BusinessRuleSettings settings, bool scheduled);
    int GetReviewLimit(BusinessRuleSettings settings, int releaseYear, int currentYear);
    void ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives);
}
