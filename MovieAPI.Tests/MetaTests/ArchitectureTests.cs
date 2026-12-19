using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Contracts.Validation;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Services;
using MovieAPI.Services.BusinessRules;
using MovieAPI.Services.Validation;
using Xunit;

namespace MovieAPI.Tests.MetaTests;

[Trait("Priority", "Critical")]
public class ArchitectureTests
{
    [Fact]
    public void EveryServiceWriteIsTaggedAndReturnsATypedResult()
    {
        var implementations = typeof(ServiceManager).Assembly.GetTypes();
        foreach (var service in typeof(IServiceManager).GetProperties())
        {
            var contract = service.PropertyType;
            var implementation = Assert.Single(implementations, t => t.IsClass && contract.IsAssignableFrom(t));
            foreach (var method in implementation.GetInterfaceMap(contract).TargetMethods)
            {
                var write = !method.Name.StartsWith("Get", StringComparison.Ordinal);
                Assert.True(write == method.IsDefined(typeof(UnitOfWorkAttribute), false),
                    $"Check [UnitOfWork] on {implementation.Name}.{method.Name}");
                if (!write) continue;

                Assert.Equal(typeof(Task<>), method.ReturnType.GetGenericTypeDefinition());
                var result = Assert.Single(method.ReturnType.GenericTypeArguments);
                Assert.True(result.IsGenericType && result.GetGenericTypeDefinition() == typeof(ServiceResult<>),
                    $"{method.Name} must return Task<ServiceResult<T>>");
            }
        }
    }

    [Fact]
    public void CompiledDependenciesPointInward()
    {
        Check(typeof(MovieSummaryResponse));
        Check(typeof(MovieMetadata));
        Check(typeof(IMovieService), typeof(MovieMetadata));
        Check(typeof(ServiceManager), typeof(IMovieService), typeof(MovieMetadata));
        Check(typeof(MovieContext), typeof(IMovieService), typeof(MovieMetadata));
        Check(typeof(MoviesV2Controller), typeof(IMovieService), typeof(MovieMetadata), typeof(MovieSummaryResponse));

        static void Check(Type component, params Type[] allowed)
        {
            var dependencies = component.Assembly.GetReferencedAssemblies()
                .Select(reference => reference.Name!)
                .Where(name => name.StartsWith("MovieApi", StringComparison.OrdinalIgnoreCase));
            var names = allowed.Select(type => type.Assembly.GetName().Name).ToArray();
            Assert.All(dependencies, name => Assert.True(names.Contains(name),
                $"{component.Assembly.GetName().Name} depends on {name}"));
        }
    }

    [Theory]
    [InlineData(typeof(MovieMetadata))]
    [InlineData(typeof(IMovieService))]
    [InlineData(typeof(ServiceManager))]
    public void InnerLayersAreIndependentOfTransportAndPersistence(Type component)
    {
        string[] frameworks = ["Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore",
            "Microsoft.Data.SqlClient", "System.Text.Json", "Asp.Versioning"];
        Assert.DoesNotContain(component.Assembly.GetReferencedAssemblies(),
            reference => frameworks.Any(prefix => reference.Name!.StartsWith(prefix, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(typeof(IValidationService), typeof(ValidationService))]
    [InlineData(typeof(IBusinessRuleValidator), typeof(BusinessRuleValidator))]
    public void TheUnitOfWorkRequiresBothValidatorsThroughContracts(Type contract, Type implementation)
    {
        Assert.Same(typeof(IMovieService).Assembly, contract.Assembly);
        Assert.Same(typeof(ServiceManager).Assembly, implementation.Assembly);
        Assert.True(contract.IsAssignableFrom(implementation));
        Assert.All(typeof(UnitOfWork).GetConstructors(), constructor =>
            Assert.Contains(constructor.GetParameters(), parameter =>
                parameter.ParameterType == contract && !parameter.IsOptional));
    }

    [Fact]
    public void ScopesShareValidatorsButKeepSeparateUnitsOfWorkAndContexts()
    {
        using var provider = new ServiceCollection()
            .AddDbContext<MovieContext>()
            .AddMovieUnitOfWork()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        AssertSingleton<IValidationService, ValidationService>();
        AssertSingleton<IBusinessRuleValidator, BusinessRuleValidator>();
        AssertScoped<IUnitOfwork>();
        AssertScoped<MovieContext>();

        void AssertSingleton<TContract, TImplementation>()
            where TContract : class
            where TImplementation : class, TContract
        {
            var shared = Assert.IsType<TImplementation>(first.ServiceProvider.GetRequiredService<TContract>());
            Assert.Same(shared, second.ServiceProvider.GetRequiredService<TContract>());
        }

        void AssertScoped<T>() where T : class
        {
            var instance = first.ServiceProvider.GetRequiredService<T>();
            Assert.Same(instance, first.ServiceProvider.GetRequiredService<T>());
            Assert.NotSame(instance, second.ServiceProvider.GetRequiredService<T>());
        }
    }

    [Theory]
    [InlineData(typeof(ValidationService))]
    [InlineData(typeof(BusinessRuleValidator))]
    public void SharedValidatorsKeepNoStateBetweenCalls(Type validator)
    {
        // Even a readonly field could retain a mutable collection or a request's frontier.
        var fields = validator.GetFields(BindingFlags.Instance | BindingFlags.Static |
            BindingFlags.Public | BindingFlags.NonPublic);
        Assert.DoesNotContain(fields, field => !field.IsLiteral);
    }

    [Fact]
    public void RepositoryWritesDoNotAcceptRequestOrResponseDtos()
    {
        var repositories = typeof(IUnitOfwork).GetProperties().Select(p => p.PropertyType);
        var writes = repositories.SelectMany(type => type.GetMethods())
            .Where(method => method.Name.StartsWith("Stage", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(writes);
        Assert.All(writes, method => Assert.DoesNotContain(method.GetParameters(),
            parameter => parameter.ParameterType.Name.EndsWith("DTO", StringComparison.Ordinal)));
    }
}
