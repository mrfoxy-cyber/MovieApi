#:property PublishAot=false
#:project ../MovieApi.Blazor.Presentation/MovieApi.Blazor.Presentation.csproj
#:project ../MovieApi.Blazor.Services/MovieApi.Blazor.Services.csproj

// Run with dotnet run --file tools/CheckFrontend.cs
using System.Collections.Immutable;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieApi.Blazor.Application;
using MovieApi.Blazor.Contracts;
using MovieApi.Blazor.Contracts.Snapshots;
using MovieApi.Blazor.Controls.Movies;
using MovieApi.Blazor.Presentation.Pages;
using MovieApi.Blazor.Services;
using Shared.Blazor.Components.Common;
using Shared.Blazor.Components.Paging;

CheckDependencies(typeof(IMovieService));
CheckDependencies(typeof(MovieCoordinator), typeof(IMovieService));
CheckDependencies(typeof(MovieCard), typeof(IMovieService), typeof(Modal));
CheckDependencies(typeof(Modal));
Check(typeof(Modal).Assembly == typeof(Pagination).Assembly && typeof(Icon).Assembly == typeof(Pagination).Assembly,
    "Modal and Icon should live alongside Pagination in Shared.Blazor.Components.");
CheckDependencies(typeof(MovieService), typeof(IMovieService), typeof(MovieDetailsResponse));
CheckDependencies(typeof(Movies), typeof(MovieCoordinator), typeof(MovieCard), typeof(IMovieService), typeof(Pagination));
Console.WriteLine("Passed  Frontend assembly dependencies point inward.");

var service = new FakeMovieService();
var page = new MovieCoordinator(service);
var otherPage = new MovieCoordinator(service);
await page.InitializeAsync(CancellationToken.None);
var initial = page.State;
var movie = initial.Movies!.Items.Single();
page.SelectMovie(movie, MovieDetailsStyle.Full);
Check(initial.SelectedMovie is null && otherPage.State.SelectedMovie is null, "Selection leaked between states.");
Check(ReferenceEquals(page.State.SelectedMovie?.Movie, movie), "Selection should reuse the movie.");
page.CloseMovie();
Check(page.State == initial && service.Reads == 1, "Opening and closing should not fetch data.");
Console.WriteLine("Passed  Selection is isolated, immutable and reuses the loaded movie.");

page.SetListView(true);
var slow = page.GoToPageAsync(2);
await page.FilterByGenreAsync("Drama");
service.Delayed.SetResult(service.FirstPage with { CurrentPage = 2 });
await slow;
Check(page.State.Library is { Genre: "Drama", ListView: true, Count: 1 } &&
    page.State.Movies?.CurrentPage == 1 && !page.State.Loading, "Stale request replaced the new results.");
service.FailNext = true;
await page.GoToPageAsync(3);
Check(page.State.FailedPage == 3 && !page.State.Loading, "Expected a retryable failure.");
await page.RetryPageAsync();
Check(page.State.FailedPage is null && page.State.Movies?.CurrentPage == 3, "Retry used the wrong page.");
Console.WriteLine("Passed  Filtering, paging, late responses and retry.");

var draft = new NewMovie("Test", 2024, 101, 1, null);
page.OpenAddMovie();
service.Result = SaveMovieResult.DuplicateTitle;
await page.SaveMovieAsync(draft);
Check(page.State.AddMovie is { Saving: false, Error: not null }, "Keep the form open after a conflict.");
service.Result = SaveMovieResult.Saved;
await page.SaveMovieAsync(draft);
Check(page.State.AddMovie is null && page.State.Library is { Search: "Test", Genre: "", ListView: true }
    && page.State.Movies?.CurrentPage == 1, "Save should refresh the library for the new title.");
Console.WriteLine("Passed  Duplicate and successful saves.");

static void CheckDependencies(Type layer, params Type[] allowed)
{
    var names = allowed.Select(type => type.Assembly.GetName().Name).ToHashSet();
    foreach (var reference in layer.Assembly.GetReferencedAssemblies())
    {
        var name = reference.Name!;
        if (name.StartsWith("MovieApi", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Shared.Blazor"))
            Check(names.Contains(name), $"{layer.Assembly.GetName().Name} should not depend on {name}.");
    }
}

static void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
}

sealed class FakeMovieService : IMovieService
{
    public MovieListSnapshot FirstPage { get; } = new(
        [new(1, "Test", 2024, "1h 41m", "Drama", "Sweden", null, new("Story", "Swedish", "Cast", []))], 1, 1, 3);
    public TaskCompletionSource<MovieListSnapshot> Delayed { get; } = new();
    public bool FailNext { get; set; }
    public int Reads { get; private set; }
    public SaveMovieResult Result { get; set; }

    public Task<MovieListSnapshot> GetMoviesAsync(int page, string search, string genre, CancellationToken cancellationToken)
    {
        Reads++;
        if (FailNext)
        {
            FailNext = false;
            throw new MovieLoadException("Simulated failure");
        }
        // Deliberately ignore cancellation to exercise the coordinator's stale-result guard.
        return page == 2 ? Delayed.Task : Task.FromResult(FirstPage with { CurrentPage = page });
    }

    public Task<ImmutableArray<GenreSnapshot>> GetGenresAsync(CancellationToken cancellationToken) =>
        Task.FromResult<ImmutableArray<GenreSnapshot>>([new(1, "Drama")]);

    public Task<SaveMovieResult> CreateAsync(NewMovie movie, CancellationToken cancellationToken) =>
        Task.FromResult(Result);
}
