#:project ../MovieApi.Blazor.Services/MovieApi.Blazor.Services.csproj
#:project ../MovieApi.Blazor.Presentation/MovieApi.Blazor.Presentation.csproj

// Run with dotnet run --file tools/CheckMovieStyles.cs
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using MovieAPI.ApiContracts.Movies.Responses;
using MovieApi.Blazor.Contracts.Snapshots;
using MovieApi.Blazor.Controls.Library;
using MovieApi.Blazor.Controls.Movies;
using MovieApi.Blazor.Presentation.Styles;
using MovieApi.Blazor.Services.Mapping;
using Shared.Blazor.Components.Paging;

var response = new MovieDetailsResponse(7, "Lost in Time", 2026, 6017, null, "Science fiction", "test.png",
    null, "Swedish", [new(1, null, "Alex", "West", null), new(2, "Stage name", "A", "B", null)],
    [new(1, "Sam", null, 4)], GenreId: 5, DefaultMinimumAge: 12, AgeOverrides: [new("SE", 15)], MinimumAge: 15);
var options = new AgeOptionsSnapshot(18, 99, [new("SE", "Sweden"), new("FI", "Finland")]);
var baseAddress = new Uri("https://movies.example/");
var movie = MovieSnapshotMapper.From(response, baseAddress, "SE");
if (movie.PosterUrl != "https://movies.example/test.png")
    throw new InvalidOperationException("The adapter should resolve the poster URL.");
if (movie.Id != 7 || movie.Runtime != "1h 40m" || movie.Country != "Missing")
    throw new InvalidOperationException("The snapshot should keep the ID and prepare display values.");

var selected = new SelectedMovieSnapshot(movie, MovieDetailsStyle.Full);

// The dialog must render completely from the page snapshot, without an API client.
await using var services = new ServiceCollection().AddLogging()
    .AddSingleton<IJSRuntime, StaticRenderRuntime>().BuildServiceProvider();
await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

await renderer.Dispatcher.InvokeAsync(async () =>
{
    var poster = (await renderer.RenderComponentAsync<MovieCard>(WithStyle(MovieStyles.Poster))).ToHtmlString();
    var compact = (await renderer.RenderComponentAsync<MovieCard>(WithStyle(MovieStyles.Compact))).ToHtmlString();
    var row = (await renderer.RenderComponentAsync<MovieRow>(WithStyle(MovieStyles.Columns))).ToHtmlString();
    var summary = await RenderFragmentAsync(MovieStyles.SummaryFor(selected.Style)(selected.Movie));
    var compactSummary = await RenderFragmentAsync(MovieStyles.SummaryFor(MovieDetailsStyle.Compact)(movie));

    foreach (var html in new[] { poster, compact, row, summary, compactSummary })
        foreach (var value in new[] { "Lost in Time", "2026", "1h 40m", "Science fiction" })
            if (!html.Contains(value)) throw new InvalidOperationException($"Missing {value} in {html}");

    if (!poster.Contains("test.png") || compact.Contains("<img") || !compact.Contains("compact"))
        throw new InvalidOperationException("Only the poster card should load artwork.");
    if (!summary.Contains("test.png") || compactSummary.Contains("<img") || !compactSummary.Contains("<h2"))
        throw new InvalidOperationException("Both summaries need a heading. Only Full should show artwork.");
    if (!row.Contains("Missing") || !summary.Contains("Missing") || row.Contains("<text") ||
        row.Split("<td ").Length != 6 || !row.Contains("15") || !summary.Contains("Default age") ||
        !summary.Contains("Viewing in SE") || !poster.Contains("15"))
        throw new InvalidOperationException($"Unexpected table or details markup: {row} {summary}");
    Console.WriteLine("Passed  One snapshot rendered as poster, compact card, table row and details summary.");

    var dialog = await renderer.RenderComponentAsync<MovieDetails>(ParameterView.FromDictionary(
        new Dictionary<string, object?>
        {
            ["Snapshot"] = selected.Movie,
            ["CanEdit"] = true,
            ["SummaryStyle"] = MovieStyles.SummaryFor(selected.Style),
            ["Style"] = (RenderFragment<MovieDetailsSnapshot>)MovieStyles.Details
        }));
    var body = dialog.ToHtmlString();
    if (!body.Contains("Edit movie")) throw new InvalidOperationException("The details should offer editing.");
    if (!body.Contains("Delete movie")) throw new InvalidOperationException("The details should offer deletion.");
    var deletion = await renderer.RenderComponentAsync<DeleteMovie>(ParameterView.FromDictionary(
        new Dictionary<string, object?>
        {
            ["Snapshot"] = new DeleteMovieSnapshot(movie.Id, movie.Title, movie.Year, movie.Rating.DefaultMinimumAge),
            ["Style"] = (RenderFragment<DeleteMovieSnapshot>)MovieStyles.DeleteWarning
        }));
    var warning = deletion.ToHtmlString();
    foreach (var value in new[] { "Delete Lost in Time (2026)?", "reviews", "Cancel", "Delete permanently", "autofocus" })
        if (!warning.Contains(value)) throw new InvalidOperationException($"Missing {value} in {warning}");
    Console.WriteLine("Passed  Delete confirmation identifies the movie, consequences and cancel action.");
    var editor = await renderer.RenderComponentAsync<MovieForm>(ParameterView.FromDictionary(
        new Dictionary<string, object?>
        {
            ["Snapshot"] = new MovieFormSnapshot([new(5, "Science fiction")], options, movie),
            ["Style"] = (RenderFragment<MovieForm>)LibraryStyles.MovieFields
        }));
    var form = editor.ToHtmlString();
    foreach (var value in new[] { "Default minimum age", "value=\"12\"", "value=\"15\"", "Sweden", "Remove override SE" })
        if (!form.Contains(value)) throw new InvalidOperationException($"Missing {value} in the age fields.");
    foreach (var value in new[] { "Edit movie", "Save changes", "Cancel", "Lost in Time", "value=\"2026\"",
        "value=\"100\"", "value=\"17\"", "value=\"5\"" })
        if (!form.Contains(value)) throw new InvalidOperationException($"Missing {value} in {form}");
    if (form.Contains("Missing") || movie.CountryValue is not null || movie.GenreId != 5)
        throw new InvalidOperationException("The form must use raw values, not display fallbacks.");
    Console.WriteLine("Passed  Edit form preserves seconds, genre ID and an empty country.");
    foreach (var value in new[] { "No synopsis yet.", "Swedish", "Alex West, Stage name", "No comment.", "4/5" })
        if (!body.Contains(value)) throw new InvalidOperationException($"Missing {value} in {body}");
    var empty = MovieSnapshotMapper.From(response with { Actors = [], Reviews = [] }, baseAddress);
    if (empty.Details.Cast != "No cast listed." || empty.Details.Reviews.Length != 0)
        throw new InvalidOperationException("Empty cast and reviews should work without an extra request.");

    var library = new LibrarySnapshot("Lost", "Drama", true, 12, [new(1, "Drama")], "SE", options);
    var header = await renderer.RenderComponentAsync<LibraryHeader>(ParameterView.FromDictionary(
        new Dictionary<string, object?>
        {
            ["Snapshot"] = library,
            ["Style"] = (RenderFragment<LibraryHeader>)LibraryStyles.Header
        }));
    var toolbar = await renderer.RenderComponentAsync<LibraryToolbar>(ParameterView.FromDictionary(
        new Dictionary<string, object?>
        {
            ["Snapshot"] = library,
            ["Style"] = (RenderFragment<LibraryToolbar>)LibraryStyles.Toolbar
        }));
    if (!header.ToHtmlString().Contains("Lost") || !toolbar.ToHtmlString().Contains("Drama") ||
        !toolbar.ToHtmlString().Contains("12") || !library.HasFilters)
        throw new InvalidOperationException("The controls should display the shared library snapshot.");
    Console.WriteLine("Passed  Library controls and details render prepared values.");
});

var first = new PaginationSnapshot(1, 3, MaxSlots: 9);
var busy = first with { Busy = true };
if (first.CanGoPrevious || !first.CanGoNext || first.SlotLimit != 3 || !first.CanGoTo(2) ||
    first.CanGoTo(1) || first.CanGoTo(4) || busy.CanGoNext || busy.CanGoTo(2) ||
    PageLayouts.Compact(1, 3, 3).Any() || !PageLayouts.AroundCurrent(1, 3, 3).SequenceEqual([1, 2, 3]))
    throw new InvalidOperationException("Unexpected pagination behavior.");
Console.WriteLine("Passed  Pagination limits, busy state and style choices.");

ParameterView WithStyle(RenderFragment<MovieSnapshot> style)
{
    return ParameterView.FromDictionary(new Dictionary<string, object?>
    {
        ["Snapshot"] = movie,
        ["Style"] = style
    });
}

async Task<string> RenderFragmentAsync(RenderFragment fragment)
{
    var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["ChildContent"] = fragment });
    return (await renderer.RenderComponentAsync<MovieGrid>(parameters)).ToHtmlString();
}

sealed class StaticRenderRuntime : IJSRuntime
{
    private const DynamicallyAccessedMemberTypes JsonMembers = DynamicallyAccessedMemberTypes.PublicConstructors
        | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties;

    public ValueTask<T> InvokeAsync<[DynamicallyAccessedMembers(JsonMembers)] T>(
        string identifier, object?[]? args) => throw new NotSupportedException();

    public ValueTask<T> InvokeAsync<[DynamicallyAccessedMembers(JsonMembers)] T>(
        string identifier, CancellationToken cancellationToken, object?[]? args) => throw new NotSupportedException();
}
