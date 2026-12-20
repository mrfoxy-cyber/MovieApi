using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using MovieAPI.ApiContracts.Movies.Requests;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieAPI.ApiContracts.Pagination;
using MovieAPI.Core.Models;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[Trait("Category", "Integration")]
[Trait("Priority", "Critical")]
[Trait("TestType", "HTTP")]
public class MovieAgeRatingTests : DatabaseFixture
{
    [Fact]
    [Trait("BusinessRule", "BR-012")]
    [Trait("TestCase", "BR-012-T01")]
    public async Task InitialAgeIsEighteenAndExplicitZeroSurvivesInsert()
    {
        var existing = await CreateMovieAsync();
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        const string movies = "/api/v2/movies";
        var options = await client.GetFromJsonAsync<AgeOptionsResponse>($"{movies}/age-options");
        Assert.Equal(18, options!.InitialMinimumAge);
        Assert.Contains("SE", options.Countries.Keys);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{movies}?viewingCountry=ZZ")).StatusCode);

        var input = new CreateMovieRequest("Unreviewed", 2024, 6000, existing.GenreId, null);
        using var unrated = await client.PostAsJsonAsync(movies, input);
        using var allAges = await client.PostAsJsonAsync(movies, input with { Title = "All ages", DefaultMinimumAge = 0 });
        Assert.Equal(HttpStatusCode.Created, unrated.StatusCode);
        Assert.Equal(HttpStatusCode.Created, allAges.StatusCode);
        Assert.Equal(18, (await Db.MovieMetadata.SingleAsync(m => m.Title == "Unreviewed")).DefaultMinimumAge);
        Assert.Equal(0, (await Db.MovieMetadata.SingleAsync(m => m.Title == "All ages")).DefaultMinimumAge);
    }

    [Fact]
    [Trait("BusinessRule", "BR-012")]
    [Trait("TestCase", "BR-012-T02")]
    public async Task CountryOverridesRoundTripAndFallBackWithoutUsingProductionCountry()
    {
        var existing = await CreateMovieAsync();
        await using var request = CreateContext();
        await using var app = await V2ControllerTests.StartApp(TestPersistence.Work(request));
        using var client = app.GetTestClient();
        const string movies = "/api/v2/movies";
        var original = await client.GetFromJsonAsync<MovieDetailsResponse>($"{movies}/{existing.Id}");
        Assert.Equal(MovieMetadata.InitialMinimumAge, original!.DefaultMinimumAge);
        var input = new CreateMovieRequest("Regional film", 2024, 6000, existing.GenreId, "Sweden", 12,
            [new(" se ", 15), new("FI", 0)]);
        using var created = await client.PostAsJsonAsync(movies, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var saved = await created.Content.ReadFromJsonAsync<MovieDetailsResponse>();
        var url = $"{movies}/{saved!.Id}";
        async Task<MovieDetailsResponse> Read(string country = "") =>
            (await client.GetFromJsonAsync<MovieDetailsResponse>($"{url}?viewingCountry={country}"))!;
        Assert.Equal(12, (await Read()).MinimumAge);
        Assert.Equal(12, (await Read("EE")).MinimumAge);
        Assert.Equal(0, (await Read("fi")).MinimumAge);
        Assert.Equal(15, (await Read("SE")).MinimumAge);
        var page = await client.GetFromJsonAsync<PagedResponse<MovieDetailsResponse>>(
            $"{movies}?viewingCountry=se&search=Regional&pageSize=1");
        var item = Assert.Single(page!.Items);
        Assert.Equal(15, item.MinimumAge);
        Assert.Equal(2, item.AgeOverrides!.Count);
        Assert.Equal(1, page.TotalItems);

        var edit = new UpdateMovieRequest("Renamed film", 2024, 6000, existing.GenreId, "Sweden");
        await Put(edit, HttpStatusCode.NoContent);
        Assert.Equal(15, (await Read("SE")).MinimumAge);
        await Put(edit with { DefaultMinimumAge = -1 }, HttpStatusCode.BadRequest);
        await Put(edit with { AgeOverrides = [new("SE", 8), new("se", 12)] }, HttpStatusCode.BadRequest);
        await Put(edit with { AgeOverrides = [new("Sweden", 12)] }, HttpStatusCode.BadRequest);
        await Put(edit with { AgeOverrides = [new("FI", 100)] }, HttpStatusCode.BadRequest);
        Assert.Equal(15, (await Read("SE")).MinimumAge);
        await Put(edit with { DefaultMinimumAge = 0, AgeOverrides = [new("SE", 9)] }, HttpStatusCode.NoContent);
        Assert.Equal(9, (await Read("SE")).MinimumAge);
        Assert.Equal(0, (await Read("FI")).MinimumAge);
        Assert.Single((await Read()).AgeOverrides!);
        await Put(edit with { AgeOverrides = [] }, HttpStatusCode.NoContent);
        Assert.Empty((await Read()).AgeOverrides!);
        Assert.Equal(0, (await Read("SE")).MinimumAge);

        await Put(edit with { AgeOverrides = [new("EE", 16)] }, HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(url)).StatusCode);
        Assert.False(await Db.Set<MovieAgeOverride>().AnyAsync(a => a.MovieId == saved.Id));

        async Task Put(UpdateMovieRequest update, HttpStatusCode expected)
        {
            using var response = await client.PutAsJsonAsync(url, update);
            Assert.Equal(expected, response.StatusCode);
        }
    }
}
