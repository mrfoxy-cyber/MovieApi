using MovieAPI.Contracts.Services;
using MovieAPI.Tests.TestDoubles;
using Xunit;

namespace MovieAPI.Tests.Controllers;

internal sealed class ControllerTestServices : IServiceManager
{
    public IActorService Actors { get; init; } = RepositoryStub.Unexpected<IActorService>();
    public IMovieService Movies { get; init; } = RepositoryStub.Unexpected<IMovieService>();
    public IReviewService Reviews { get; init; } = RepositoryStub.Unexpected<IReviewService>();
    public IGenreService Genres { get; init; } = RepositoryStub.Unexpected<IGenreService>();
    public IPersonService Persons { get; init; } = RepositoryStub.Unexpected<IPersonService>();
    public IReportService Reports { get; init; } = RepositoryStub.Unexpected<IReportService>();

    // Stub one async service call and verify the controller forwards the expected arguments.
    public static TService Returns<TService, TResult>(string method, TResult result, params object?[] arguments)
        where TService : class =>
        RepositoryStub.For<TService>((called, actual) =>
        {
            Assert.Equal(method, called);
            Assert.Equal(arguments, actual);
            return Task.FromResult(result);
        });
}
