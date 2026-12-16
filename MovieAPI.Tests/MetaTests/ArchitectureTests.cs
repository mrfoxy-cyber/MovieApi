using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Data.Repositories;
using MovieAPI.Services.BusinessRules;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Services;
using Xunit;

namespace MovieAPI.Tests.MetaTests;

[Trait("Priority", "Critical")]
public class ArchitectureTests
{
    [Fact]
    public void CompiledDependenciesPointInward()
    {
        Check(typeof(MovieMetadata));
        Check(typeof(IMovieService), typeof(MovieMetadata));
        Check(typeof(ServiceManager), typeof(IMovieService), typeof(MovieMetadata));
        Check(typeof(MovieContext), typeof(IMovieService), typeof(MovieMetadata));
        Check(typeof(MoviesV2Controller), typeof(IMovieService), typeof(MovieMetadata));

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

    [Fact]
    public void TheUnitOfWorkRequiresAValidatorThroughContracts()
    {
        Assert.Same(typeof(IMovieService).Assembly, typeof(IBusinessRuleValidator).Assembly);
        Assert.Same(typeof(ServiceManager).Assembly, typeof(BusinessRuleValidator).Assembly);
        Assert.All(typeof(UnitOfWork).GetConstructors(), constructor =>
            Assert.Contains(constructor.GetParameters(), parameter =>
                parameter.ParameterType == typeof(IBusinessRuleValidator) && !parameter.IsOptional));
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
