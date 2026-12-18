using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[Trait("Priority", "High")]
public class ResponseContractTests
{
    [Fact]
    public async Task PostAndPutAdvertiseDedicatedRequestBodiesWithoutGeneratedIds()
    {
        await using var app = await V2ControllerTests.StartApp(new TestUnitOfWork());
        var bodies = app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(group => group.Items)
            .Where(action => action.HttpMethod is "POST" or "PUT")
            .SelectMany(action => action.ParameterDescriptions)
            .Where(parameter => parameter.Source == BindingSource.Body)
            .Select(parameter => parameter.Type).ToArray();

        Type[] expected = [typeof(ActorCreateDTO), typeof(ActorUpdateDTO), typeof(PersonUpdateDTO),
            typeof(GenreCreateDTO), typeof(GenreUpdateDTO), typeof(MovieCreateDTO), typeof(MovieUpdateDTO),
            typeof(MovieDetailsUpdateDTO), typeof(ReviewCreateDTO), typeof(LoginRequest)];
        Assert.Equal(expected.OrderBy(t => t.Name), bodies.OrderBy(t => t.Name));
        Assert.All(bodies, type => Assert.Null(type.GetProperty("Id")));
    }

    [Fact]
    public async Task XmlResponseCodesMatchApiExplorerForEveryAction()
    {
        await using var app = await V2ControllerTests.StartApp(new TestUnitOfWork());
        var assembly = typeof(GenresV2Controller).Assembly;
        var xml = XDocument.Load(Path.ChangeExtension(assembly.Location, ".xml"));
        var actions = app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(group => group.Items).ToList();
        Assert.NotEmpty(actions);

        foreach (var action in actions)
        {
            var descriptor = Assert.IsType<ControllerActionDescriptor>(action.ActionDescriptor);
            var method = descriptor.MethodInfo;
            var name = $"M:{method.DeclaringType!.FullName}.{method.Name}";
            var member = Assert.Single(xml.Descendants("member"),
                entry => entry.Attribute("name")?.Value.Split('(')[0] == name);
            var documented = member.Elements("response").Select(entry => (int)entry.Attribute("code")!).Order().ToArray();
            var advertised = action.SupportedResponseTypes.Select(response => response.StatusCode).Order().ToArray();
            Assert.True(documented.Length > 0 && documented.SequenceEqual(advertised),
                $"{name}: XML [{string.Join(", ", documented)}], API Explorer [{string.Join(", ", advertised)}]");
        }
    }

    [Fact]
    public async Task RenameGenreReturnsExactlyTheAdvertisedStatusesAndBodyTypes()
    {
        var work = new TestUnitOfWork
        {
            PendingChanges = true,
            Genres = RepositoryStub.For<IGenreRepository>((method, args) => method switch
            {
                nameof(IGenreRepository.GetGenreAsync) => Task.FromResult<GenreDTO?>(
                    (int)args![0]! == 7 ? new GenreDTO { Id = 7, Name = "Drama" } : null),
                nameof(IGenreRepository.StageUpdateAsync) => Task.FromResult<GenreDTO?>(
                    new GenreDTO { Id = 7, Name = (string)args![1]! }),
                _ => throw new InvalidOperationException(method)
            })
        };
        await using var app = await V2ControllerTests.StartApp(work);
        using var client = app.GetTestClient();
        var action = Assert.Single(app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(group => group.Items),
            item => item.ActionDescriptor is ControllerActionDescriptor descriptor &&
                    descriptor.MethodInfo.DeclaringType == typeof(GenresV2Controller) &&
                    descriptor.MethodInfo.Name == nameof(GenresV2Controller.UpdateGenre));
        var advertised = action.SupportedResponseTypes.ToDictionary(response => (HttpStatusCode)response.StatusCode,
            response => response.Type);

        using var renamed = await client.PutAsJsonAsync("/api/v2/genres/7", new { name = "Comedy" });
        Assert.Equal(HttpStatusCode.NoContent, renamed.StatusCode);
        Assert.Empty(await renamed.Content.ReadAsByteArrayAsync());
        Assert.Equal(typeof(void), advertised[renamed.StatusCode]);

        using var invalid = await client.PutAsJsonAsync("/api/v2/genres/7", new { name = " " });
        using var missing = await client.PutAsJsonAsync("/api/v2/genres/999", new { name = "Comedy" });
        using var unsupported = await client.PutAsync("/api/v2/genres/7", new StringContent("Comedy"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, unsupported.StatusCode);

        work.PendingChanges = true;
        work.Save = () => throw new BusinessRuleConflictException(ErrorMessages.DocumentaryActorLimitReached(10));
        using var conflict = await client.PutAsJsonAsync("/api/v2/genres/7", new { name = "Documentary" });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        foreach (var response in new[] { invalid, missing, unsupported, conflict })
        {
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((int)response.StatusCode, body.GetProperty("status").GetInt32());
            var hasErrors = body.TryGetProperty("errors", out var errors);
            Assert.Equal(hasErrors ? typeof(ValidationProblemDetails) : typeof(ProblemDetails), advertised[response.StatusCode]);
            if (response == invalid) Assert.True(errors.TryGetProperty("Name", out _));
        }
        Assert.Equal(5, advertised.Count);
        Assert.Equal(2, work.SaveCalls); // One accepted rename and one rejected by the save hook.
    }
}
