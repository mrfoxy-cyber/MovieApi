using MovieAPI.Services.BusinessRules;
using MovieAPI.Core.Models;
using MovieAPI.Core.Errors;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[Trait("TestType", "Model unit")]
[Trait("Priority", "Critical")]
public class MovieBusinessRuleTests
{
    [Fact]
    public void CastLimitDistinguishesAssignmentsFromMovieEditsAndPolicyChanges()
    {
        var settings = new BusinessRuleSettings { MaxActorsPerDocumentary = 2 };
        settings.ValidateCast("Drama", 3, 1, false);
        settings.ValidateCast("Documentary", 1, 1, false);
        settings.ValidateCast("Documentary", 3, -1, false);
        var assignment = Assert.Throws<BusinessRuleConflictException>(() =>
            settings.ValidateCast("Documentary", 2, 1, false));
        Assert.Equal(ErrorMessages.GenreActorLimitReached("Documentary", 2), assignment.Message);
        var edit = Assert.Throws<BusinessRuleValidationException>(() =>
            settings.ValidateCast("documentary", 3, 0, false));
        Assert.Equal("GenreId", edit.Field);
        Assert.Throws<BusinessRuleConflictException>(() => settings.ValidateCast("Documentary", 3, 0, true));
    }

    [Fact]
    public void BudgetLimitsAreInclusiveAndPreserveFailureKinds()
    {
        var settings = new BusinessRuleSettings { MinMovieBudget = 10, MaxDocumentaryBudget = 100 };
        settings.ValidateMinimumBudget(10);
        settings.ValidateGenreBudget("Documentary", 100, "EUR", false);
        settings.ValidateGenreBudget("Comedy", 101, "EUR", false);
        Assert.Throws<BusinessRuleValidationException>(() => settings.ValidateMinimumBudget(9.9999m));
        var edit = Assert.Throws<BusinessRuleValidationException>(() =>
            settings.ValidateGenreBudget("Documentary", 100.0001m, "EUR", false));
        Assert.Equal("BudgetAmount", edit.Field);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("EUR", 100), edit.Message);
        Assert.Throws<BusinessRuleConflictException>(() =>
            settings.ValidateGenreBudget("Documentary", 101, "EUR", true));
    }

    [Fact]
    [Trait("BusinessRule", "BR-008")]
    [Trait("TestCase", "BR-008-T01")]
    public void BudgetAllowsZeroButRejectsANegativeAmount()
    {
        var budget = new Budget { Amount = 10m };
        budget.Amount = 0m;

        Assert.Throws<ArgumentOutOfRangeException>(() => budget.Amount = -0.0001m);
        Assert.Equal(0m, budget.Amount);
    }
}
