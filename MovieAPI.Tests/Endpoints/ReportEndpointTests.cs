using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Contracts.DTOs.Reports;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Presentation;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

[Trait("Priority", "High")]
public class ReportEndpointTests
{
    [Theory]
    [InlineData("movies/top5pergenre", nameof(IReportRepository.GetTopFivePerGenreAsync))]
    [InlineData("movies/average-ratings", nameof(IReportRepository.GetAverageRatingsAsync))]
    [InlineData("actors/most-active", nameof(IReportRepository.GetMostActiveActorsAsync))]
    [InlineData("movies/longest-per-country", nameof(IReportRepository.GetLongestPerCountryAsync))]
    [InlineData("genres/popular", nameof(IReportRepository.GetPopularGenresAsync))]
    public async Task ReportsForwardPagingAndDoNotSave(string route, string expectedMethod)
    {
        var work = new TestUnitOfWork();
        work.Reports = RepositoryStub.For<IReportRepository>((method, args) =>
        {
            Assert.False(work.InTransaction);
            Assert.Equal(expectedMethod, method);
            var paging = Assert.IsType<PagingParameters>(args![0]);
            Assert.Equal((2, 100), (paging.Page, paging.PageSize));
            return method switch
            {
                nameof(IReportRepository.GetAverageRatingsAsync) or nameof(IReportRepository.GetPopularGenresAsync) =>
                    Task.FromResult(new PagedResult<GenreReportDTO>([], 0, 2, 100)),
                nameof(IReportRepository.GetMostActiveActorsAsync) =>
                    Task.FromResult(new PagedResult<ActorReportDTO>([], 0, 2, 100)),
                _ => Task.FromResult(new PagedResult<MovieReportDTO>([], 0, 2, 100))
            };
        });
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        foreach (var prefix in new[] { "/api/reports", "/api/v2/reports" })
        {
            using var response = await client.GetAsync($"{prefix}/{route}?page=2&pageSize=150");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(0, result.RootElement.GetProperty("items").GetArrayLength());
            Assert.Equal(100, result.RootElement.GetProperty("pageSize").GetInt32());
        }
        Assert.Equal(0, work.SaveCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MostReviewedReturnsMovieOrNotFound(bool exists)
    {
        var work = new TestUnitOfWork
        {
            Reports = RepositoryStub.For<IReportRepository>((method, _) =>
            {
                Assert.Equal(nameof(IReportRepository.GetMovieWithMostReviewsAsync), method);
                return Task.FromResult<MovieReportDTO?>(exists
                    ? new MovieReportDTO { Movie = new MovieDTO { Id = 7, Title = "Example" }, ReviewCount = 3, AverageRating = 4 }
                    : null);
            })
        };
        await using var app = await StartApp(work);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/api/reports/movies/with-most-reviews");
        Assert.Equal(exists ? HttpStatusCode.OK : HttpStatusCode.NotFound, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (exists)
            Assert.Equal(7, body.RootElement.GetProperty("movie").GetProperty("id").GetInt32());
        else
            Assert.Equal("No movies have reviews yet.", body.RootElement.GetProperty("detail").GetString());
        Assert.Equal(0, work.SaveCalls);
    }

    [Fact]
    public async Task InvalidReportPagingReturnsBadRequest()
    {
        await using var app = await StartApp(new TestUnitOfWork());
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/api/reports/genres/popular?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<WebApplication> StartApp(IUnitOfwork work)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        builder.Services.AddScoped<IServiceManager>(_ => ServiceManager.Create(work));
        builder.Services.AddControllers(options =>
            {
                options.Filters.Add<ControllerTimingFilter>();
                options.Filters.Add(new ResponseContractFilter());
            })
            .AddMovieJson()
            .AddApplicationPart(typeof(ReportsV2Controller).Assembly);
        builder.Services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new Asp.Versioning.ApiVersion(2, 0);
            options.AssumeDefaultVersionWhenUnspecified = true;
            options.ReportApiVersions = true;
            options.ApiVersionReader = new Asp.Versioning.UrlSegmentApiVersionReader();
        }).AddMvc();
        var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }
}
