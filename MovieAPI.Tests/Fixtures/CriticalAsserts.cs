using Microsoft.EntityFrameworkCore;
using MovieAPI.Data;
using Xunit;

namespace MovieAPI.Tests.Fixtures;

[AttributeUsage(AttributeTargets.Class)]
public sealed class CriticalAssertsAttribute : Attribute;

internal static class BusinessRuleChecks
{
    public static async Task VerifyAsync(MovieContext context)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sql", "BusinessRuleViolations.sql");
        var sql = await File.ReadAllTextAsync(path);
        var violations = await context.Database.SqlQueryRaw<string>(sql).ToListAsync();
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
