using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using MovieAPI.Services.BusinessRules;

namespace MovieAPI.Tests;

// Direct repository and unit of work tests use the same service policies as the host.
internal static class TestPersistence
{
    internal static UnitOfWork Work(MovieContext context) => new(context, new BusinessRuleValidator());
    internal static MovieRepository Movies(MovieContext context) => new(context, new BusinessRuleValidator());
    internal static ReportRepository Reports(MovieContext context) => new(context, Movies(context));
}
