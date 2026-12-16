using MovieAPI.Contracts.Validation;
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
        Assert.Null(settings.ValidateCast("Drama", 4, true, false));
        Assert.Null(settings.ValidateCast("Documentary", 2, true, false));
        Assert.Null(settings.ValidateCast("Documentary", 2, false, false));
        var assignment = Assert.IsType<ConflictError>(settings.ValidateCast("Documentary", 3, true, false));
        Assert.Equal(ErrorMessages.GenreActorLimitReached("Documentary", 2), assignment.Message);
        var edit = Assert.IsType<ValidationError>(settings.ValidateCast("documentary", 3, false, false));
        Assert.Equal("GenreId", edit.Field);
        Assert.IsType<ConflictError>(settings.ValidateCast("Documentary", 3, false, true));
    }

    [Fact]
    public void BudgetLimitsAreInclusiveAndPreserveFailureKinds()
    {
        var settings = new BusinessRuleSettings { MinMovieBudget = 10, MaxDocumentaryBudget = 100 };
        Assert.Null(BudgetRules.ValidateMinimumBudget(settings.MinMovieBudget, 10));
        Assert.Null(settings.ValidateGenreBudget("Documentary", 100, "EUR", false));
        Assert.Null(settings.ValidateGenreBudget("Comedy", 101, "EUR", false));
        Assert.IsType<ValidationError>(BudgetRules.ValidateMinimumBudget(settings.MinMovieBudget, 9.9999m));
        var edit = Assert.IsType<ValidationError>(settings.ValidateGenreBudget("Documentary", 100.0001m, "EUR", false));
        Assert.Equal("BudgetAmount", edit.Field);
        Assert.Equal(ErrorMessages.DocumentaryBudgetLimitExceeded("EUR", 100), edit.Message);
        Assert.IsType<ConflictError>(settings.ValidateGenreBudget("Documentary", 101, "EUR", true));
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
