#:property PublishAot=false
#:project ../MovieApi.Blazor.Presentation/MovieApi.Blazor.Presentation.csproj
#:project ../MovieApi.Blazor.Services/MovieApi.Blazor.Services.csproj
#:project ../Shared.Blazor.Application/Shared.Blazor.Application.csproj

// Run with dotnet run --file tools/CheckFrontend.cs
using System.Collections.Immutable;
using System.Net;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieApi.Blazor.Application;
using MovieApi.Blazor.Contracts;
using MovieApi.Blazor.Contracts.Snapshots;
using MovieApi.Blazor.Controls.Movies;
using MovieApi.Blazor.Presentation.Pages;
using MovieApi.Blazor.Services;
using Shared.Blazor.Application.Startup;
using Shared.Blazor.Components.Common;
using Shared.Blazor.Components.Paging;

CheckDependencies(typeof(IMovieService));
CheckDependencies(typeof(MovieCoordinator), typeof(IMovieService));
CheckDependencies(typeof(MovieCard), typeof(IMovieService), typeof(Modal));
CheckDependencies(typeof(Modal));
Check(typeof(Modal).Assembly == typeof(Pagination).Assembly && typeof(Icon).Assembly == typeof(Pagination).Assembly,
    "Modal and Icon should live alongside Pagination in Shared.Blazor.Components.");
CheckDependencies(typeof(StartupCoordinator));
CheckDependencies(typeof(MovieService), typeof(IMovieService), typeof(MovieDetailsResponse), typeof(StartupCoordinator));
CheckDependencies(typeof(Movies), typeof(MovieCoordinator), typeof(MovieCard), typeof(IMovieService), typeof(Pagination));
Console.WriteLine("Passed  Frontend assembly dependencies point inward.");

var timing = new StartupOptions(TimeSpan.FromSeconds(3), TimeSpan.FromMilliseconds(1));
using var api = new StartupApi((attempt, _) => attempt switch
{
    1 => throw new HttpRequestException(HttpRequestError.ConnectionError),
    2 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)),
    _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent))
});
var startup = new StartupCoordinator(new MovieApiStartupProbe(api), timing);
await startup.StartAsync(default);
await startup.StartAsync(default);
Check(startup.State == StartupState.Ready && api.Calls == 3, "Ready should persist for this circuit.");

using var wrongUrl = new StartupApi((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
var wrongApi = new StartupCoordinator(new MovieApiStartupProbe(wrongUrl), timing);
await wrongApi.StartAsync(default);
Check(wrongApi.State == StartupState.Failed && wrongUrl.Calls == 1, "A missing endpoint should fail immediately.");

using var slowApi = new StartupApi(async (attempt, token) =>
{
    if (attempt == 1) await Task.Delay(Timeout.Infinite, token);
    return new HttpResponseMessage(HttpStatusCode.NoContent);
});
var slowStartup = new StartupCoordinator(new MovieApiStartupProbe(slowApi), timing with { Timeout = TimeSpan.FromMilliseconds(150) });
await slowStartup.StartAsync(default).WaitAsync(TimeSpan.FromSeconds(3));
Check(slowStartup.State == StartupState.Failed, "The deadline must cancel even an in-flight check.");
await slowStartup.StartAsync(default);
Check(slowStartup.State == StartupState.Ready && slowApi.Calls == 2, "Try again should start a fresh check.");

using var lifetime = new CancellationTokenSource();
using var busyApi = new StartupApi(async (_, token) =>
{
    await Task.Delay(Timeout.Infinite, token);
    return new HttpResponseMessage(HttpStatusCode.NoContent);
});
var busy = new StartupCoordinator(new MovieApiStartupProbe(busyApi), timing);
var first = busy.StartAsync(lifetime.Token);
var second = busy.StartAsync(lifetime.Token);
Check(busy.State == StartupState.Waiting && !second.IsCompleted && busyApi.Calls == 1, "Share an active check.");
lifetime.Cancel();
await Task.WhenAll(first, second);
Check(busy.State == StartupState.Starting, "Leaving the page should cancel the check without showing failure.");
Console.WriteLine("Passed  Startup waits, shares work, times out, recovers and cancels.");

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

var draft = new MovieDraft("Test", 2024, 6060, 1, null, 12, [new("SE", 15)]);
page.OpenAddMovie();
service.Result = SaveMovieResult.DuplicateTitle;
await page.SaveMovieAsync(draft);
Check(page.State.Form is { Saving: false, Error: not null }, "Keep the form open after a conflict.");
service.Result = SaveMovieResult.Saved;
await page.SaveMovieAsync(draft);
Check(page.State.Form is null && page.State.Library is { Search: "Test", Genre: "", ListView: true }
    && page.State.Movies?.CurrentPage == 1, "Save should refresh the library for the new title.");
Console.WriteLine("Passed  Duplicate and successful saves.");

await page.FilterByGenreAsync("Drama");
await page.GoToPageAsync(3);
page.SelectMovie(movie, MovieDetailsStyle.Full);
var beforeEdit = page.State;
page.EditSelectedMovie();
Check(ReferenceEquals(page.State.Form?.Original, movie), "The form must use the selected movie.");
await page.SaveMovieAsync(draft with { Country = movie.CountryValue });
Check(page.State.Form is { Saving: false, Error: not null } && service.LastUpdate is null,
    "An unchanged draft must not send an update.");
page.CloseForm();
Check(page.State == beforeEdit && service.LastUpdate is null, "Cancel should restore details without saving.");

page.EditSelectedMovie();
var changes = draft with { Title = "Test edited", Country = "Denmark", DurationSeconds = 6077 };
service.Result = SaveMovieResult.DuplicateTitle;
await page.SaveMovieAsync(changes);
Check(page.State.Form is { Saving: false, Error: not null } && page.State.SelectedMovie == beforeEdit.SelectedMovie,
    "A failed edit should allow retry without losing the selection.");
service.Result = new(true, "Review limit changed.");
await page.SaveMovieAsync(changes);
Check(service.LastUpdate == (movie.Id, changes) && service.Creates == 2, "Edit must update the original ID, never create.");
Check(page.State.Form is null && page.State.SelectedMovie is null && page.State.Movies?.CurrentPage == 3 &&
    page.State.Library is { Search: "Test", Genre: "Drama", ListView: true } &&
    page.State.LibraryNotice?.Contains("Review limit changed.") == true, "Edit should preserve context and show the notice.");
Console.WriteLine("Passed  Edit, cancel, conflict, retry and refresh preserve the target and filters.");

await page.PreviewCountryAsync("SE");
Check(service.ViewingCountry == "SE" && page.State.Library.ViewingCountry == "SE" &&
    page.State.Movies!.CurrentPage == 3, "The selected country must reach the API without changing pages.");
page.SelectMovie(movie, MovieDetailsStyle.Full);
page.EditSelectedMovie();
var ageOnly = draft with { Country = movie.CountryValue, AgeOverrides = [new("SE", 0)] };
await page.SaveMovieAsync(ageOnly);
Check(service.LastUpdate == (movie.Id, ageOnly) && service.ViewingCountry == "SE",
    "An override alone is a change and refreshing must preserve the viewing country.");
Console.WriteLine("Passed  Viewing country and age-only changes.");

page.SelectMovie(movie, MovieDetailsStyle.Compact);
var beforeDelete = page.State;
page.RequestDelete();
var cancelled = page.State.DeleteConfirmation!;
Check(cancelled is { Id: 7, Title: "Test", Year: 2024 }, "Confirm the selected movie by ID, title and year.");
page.CancelDelete();
Check(page.State == beforeDelete && service.Deletes.Count == 0, "Cancel must restore the original details.");
page.RequestDelete();
await page.ConfirmDeleteAsync(cancelled);
Check(service.Deletes.Count == 0, "An old confirmation must not authorize a new request.");

var confirmation = page.State.DeleteConfirmation!;
var deleting = page.ConfirmDeleteAsync(confirmation);
await page.ConfirmDeleteAsync(confirmation);
page.CancelDelete();
Check(page.State.DeleteConfirmation is { Deleting: true } && service.Deletes.SequenceEqual([movie.Id]),
    "A pending delete must ignore double clicks and cancellation.");
service.DeleteReply.SetResult(DeleteMovieResult.Failed);
await deleting;
Check(page.State.DeleteConfirmation is { Deleting: false, Error: not null } &&
    page.State.Movies == beforeDelete.Movies, "A failed delete must keep the selection and allow retry.");

service.DeleteReply = new();
service.DeleteReply.SetResult(DeleteMovieResult.Deleted);
var remaining = movie with { Id = 8, Title = "Test 2" };
service.RefreshedPage = new([remaining], 11, 2, 2);
var reads = service.Reads;
await page.ConfirmDeleteAsync(page.State.DeleteConfirmation!);
Check(service.Deletes.SequenceEqual([7, 7]) && page.State.SelectedMovie is null && page.State.DeleteConfirmation is null &&
    page.State.Library is { Search: "Test", Genre: "Drama", ListView: true } &&
    page.State.Movies?.CurrentPage == 2 && service.Reads == reads + 2 && page.State.Movies.Items.Single() == remaining,
    "Deleting the last item on page three should reload page two with the same filters and view.");

page.SelectMovie(remaining, MovieDetailsStyle.Full);
page.RequestDelete();
service.DeleteReply = new();
service.DeleteReply.SetResult(DeleteMovieResult.NotFound);
service.RefreshedPage = new([], 0, 1, 0);
await page.ConfirmDeleteAsync(page.State.DeleteConfirmation!);
Check(service.Deletes.Last() == remaining.Id && page.State.Movies?.TotalItems == 0 &&
    page.State.DeleteConfirmation is null && page.State.LibraryNotice?.Contains("already missing") == true,
    "A missing movie should refresh stale results without claiming a successful delete.");
Console.WriteLine("Passed  Delete confirmation, cancellation, stale clicks, retry, paging and missing movies.");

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

sealed class StartupApi(Func<int, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler, IHttpClientFactory
{
    public int Calls { get; private set; }
    public HttpClient CreateClient(string name) =>
        new(this, disposeHandler: false) { BaseAddress = new Uri("https://movies.example/") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.Method != HttpMethod.Get || request.RequestUri?.PathAndQuery != "/health/ready")
            throw new InvalidOperationException("Startup may only check readiness.");
        return respond(++Calls, token);
    }
}

sealed class FakeMovieService : IMovieService
{
    public MovieListSnapshot FirstPage { get; } = new(
        [new(7, "Test", 2024, "1h 41m", "Drama", "Sweden", null, new("Story", "Swedish", "Cast", []),
            6060, 1, "Sweden", new(12, [new("SE", 15)], 12, ""))], 1, 1, 3);
    public TaskCompletionSource<MovieListSnapshot> Delayed { get; } = new();
    public bool FailNext { get; set; }
    public int Reads { get; private set; }
    public int Creates { get; private set; }
    public (int Id, MovieDraft Draft)? LastUpdate { get; private set; }
    public SaveMovieResult Result { get; set; } = SaveMovieResult.Saved;
    public List<int> Deletes { get; } = [];
    public TaskCompletionSource<DeleteMovieResult> DeleteReply { get; set; } = new();
    public MovieListSnapshot? RefreshedPage { get; set; }

    public Task<DeleteMovieResult> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        Deletes.Add(id);
        return DeleteReply.Task;
    }

    public string? ViewingCountry { get; private set; }
    public Task<MovieListSnapshot> GetMoviesAsync(int page, string search, string genre, string viewingCountry, CancellationToken cancellationToken)
    {
        ViewingCountry = viewingCountry;
        Reads++;
        if (RefreshedPage is { } refreshed)
            return Task.FromResult(refreshed with { CurrentPage = page, Items = page > refreshed.TotalPages ? [] : refreshed.Items });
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

    public Task<AgeOptionsSnapshot> GetAgeOptionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AgeOptionsSnapshot(18, 99, [new("SE", "Sweden")]));

    public Task<SaveMovieResult> CreateAsync(MovieDraft movie, CancellationToken cancellationToken)
    {
        Creates++;
        return Task.FromResult(Result);
    }

    public Task<SaveMovieResult> UpdateAsync(int id, MovieDraft movie, CancellationToken cancellationToken)
    {
        LastUpdate = (id, movie);
        return Task.FromResult(Result);
    }
}
