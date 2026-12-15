using MovieAPI.Core.Models;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[Trait("TestType", "Model unit")]
[Trait("Priority", "Critical")]
public class MovieBusinessRuleTests
{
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
