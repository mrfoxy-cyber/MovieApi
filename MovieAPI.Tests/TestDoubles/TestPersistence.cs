using Microsoft.Extensions.Logging;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using MovieAPI.Services.BusinessRules;
using MovieAPI.Services.Validation;

namespace MovieAPI.Tests;

// Direct repository and unit of work tests use the same service policies as the host.
internal static class TestPersistence
{
    internal static UnitOfWork Work(MovieContext context, ILoggerFactory? loggerFactory = null) =>
        new(context, new ValidationService(), new BusinessRuleValidator(), loggerFactory: loggerFactory);
    internal static MovieRepository Movies(MovieContext context) => new(context, new ValidationService());
    internal static ReportRepository Reports(MovieContext context) => new(context, Movies(context));
}
