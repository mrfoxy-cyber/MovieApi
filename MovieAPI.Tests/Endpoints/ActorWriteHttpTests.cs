using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Data.Repositories;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[CriticalAsserts]
[Trait("Priority", "Critical")]
[Trait("Category", "Integration")]
public class ActorWriteHttpTests : DatabaseFixture
{
    [Fact]
    public async Task CreateGeneratesTheActorIdAndUpdatesUseTheRouteId()
    {
        await using var context = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(context));
        using var client = app.GetTestClient();
        using var created = await client.PostAsJsonAsync("/api/v2/actors/Create",
            new { name = "Alex", lastName = "Rivera", stageName = "Alex Rivers" });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var actor = await created.Content.ReadFromJsonAsync<ActorDTO>();
        Assert.True(actor!.Id > 0);
        Assert.EndsWith($"/api/v2/actors/{actor.Id}", created.Headers.Location!.ToString());
        var stored = await Db.Actor.AsNoTracking().Include(a => a.Person).SingleAsync();
        Assert.Equal(actor.Id, stored.Id);
        Assert.True(stored.Person.Id > 0);

        // An older client may still echo the response ID in the body.
        using var updated = await client.PutAsJsonAsync(created.Headers.Location,
            new { id = -1, name = "Alex", lastName = "Rivera", stageName = "New stage name" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var fetched = await client.GetFromJsonAsync<ActorDTO>(created.Headers.Location);
        Assert.Equal(actor.Id, fetched!.Id);
        Assert.Equal("New stage name", fetched.StageName);

        using var person = await client.PutAsJsonAsync($"/api/v2/persons/{stored.Person.Id}",
            new { id = -1, name = "Alexandra", lastName = "Rivera" });
        Assert.Equal(HttpStatusCode.OK, person.StatusCode);
        var saved = await person.Content.ReadFromJsonAsync<PersonDTO>();
        Assert.Equal(stored.Person.Id, saved!.Id);
        Assert.Equal("Alexandra", saved.Name);
    }
}
