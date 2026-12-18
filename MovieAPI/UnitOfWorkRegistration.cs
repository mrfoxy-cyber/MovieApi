using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Data.Repositories;
using MovieAPI.Services.BusinessRules;
using MovieAPI.Services.Validation;

namespace MovieAPI;

public static class UnitOfWorkRegistration
{
    /// <summary>Share stateless validators across scopes. Each scoped unit of work owns its transaction state.</summary>
    public static IServiceCollection AddMovieUnitOfWork(this IServiceCollection services) =>
        services.AddSingleton<IValidationService, ValidationService>()
            .AddSingleton<IBusinessRuleValidator, BusinessRuleValidator>()
            .AddScoped<IUnitOfwork, UnitOfWork>();
}
