using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Validation;
using MovieAPI.Data.Repositories;
using MovieAPI.Services.BusinessRules;
using MovieAPI.Services.Validation;

namespace MovieAPI;

public static class UnitOfWorkRegistration
{
    /// <summary>Register both kinds of validation with the unit of work. The caller supplies MovieContext and optionally a clock.</summary>
    public static IServiceCollection AddMovieUnitOfWork(this IServiceCollection services) =>
        services.AddScoped<IValidationService, ValidationService>()
            .AddScoped<IBusinessRuleValidator, BusinessRuleValidator>()
            .AddScoped<IUnitOfwork, UnitOfWork>();
}
