using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Rules;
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
        // Some migration tests finish on a schema that predates age ratings.
        var countries = await context.Database.SqlQueryRaw<string>("""
            IF OBJECT_ID(N'dbo.MovieAgeOverride', N'U') IS NULL
                SELECT CAST(NULL AS varchar(2)) AS [Value] WHERE 1 = 0;
            ELSE
                SELECT DISTINCT CountryCode AS [Value] FROM dbo.MovieAgeOverride;
            """).ToListAsync();
        foreach (var code in countries)
            if (!MovieAgeRules.IsCountryCode(code))
                violations.Add($"BR-012 unsupported viewing country {code}");
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
