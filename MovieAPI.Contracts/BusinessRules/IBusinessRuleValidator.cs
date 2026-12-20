using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Core.Snapshots;

namespace MovieAPI.Contracts.BusinessRules;

/// <summary>Apply business policy to values collected inside the caller's transaction.</summary>
/// <remarks>Check the combined changes and references before saving,
/// then check movie snapshots and actual archive changes before commit. No method owns a transaction or performs I/O.</remarks>
public interface IBusinessRuleValidator
{
    ValidationPlan PlanValidation(ChangeFrontier changes);
    ValidationError? ValidateViewingCountry(string? code);
    ValidationError MissingReference(ReferenceEdit reference);
    IEnumerable<ValidationError> ValidateRelationships(RelationshipPlan changes, RelationshipFacts stored);
    ValidationError? ValidateMinimumBudget(decimal minimum, decimal amount);
    ReviewRefreshPlan PlanReviewRefresh(ValidationPlan plan, IEnumerable<ReviewChangeSnapshot> reviews);
    ValidationError? ValidateCast(BusinessRuleSettings settings, MovieLimitSnapshot movie,
        bool castIncreased, bool ruleOrGenreChanged);
    ValidationError? ValidateBudget(BusinessRuleSettings settings, MovieLimitSnapshot movie,
        bool ruleOrLookupChanged);
    ReviewSchedule GetReviewSchedule(BusinessRuleSettings settings, bool scheduled);
    int GetReviewLimit(BusinessRuleSettings settings, int releaseYear, int currentYear);
    ConflictError? ValidateRefresh(ReviewRefreshPlan plan, IEnumerable<int> moviesWithNewArchives);
}
