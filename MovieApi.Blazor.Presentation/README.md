# Movie library

Run MovieAPI and MovieApi.Blazor together using their HTTPS profiles. Both `/` and `/movies` open [Movies.razor](Pages/Movies.razor).

## What happens before the first movie request?

```mermaid
flowchart TD
    Gate[StartupGate shows Connecting to MovieAPI] --> Coordinator[StartupCoordinator]
    Coordinator --> Probe[MovieApiStartupProbe calls GET /health/ready]
    Probe -->|Still starting| Wait[Wait 500 ms]
    Wait --> Coordinator
    Probe -->|204 Ready| Render[Gate renders ChildContent]
    Render --> Movies[Movies initializes MovieCoordinator]
    Movies --> List[Movie list]
    Movies --> Genres[Genres]
    Movies --> Ages[Age options]
    Coordinator -->|15 seconds elapsed or check failed| Error[Show one Try again button]
    Error -->|Click| Coordinator
```

1. [Routes.razor](../MovieApi.Blazor/Components/Routes.razor) wraps the library routes in [StartupGate](../MovieApi.Blazor/Components/StartupGate.razor). The markup inside the gate becomes a render fragment called `ChildContent`. Blazor creates the Movies page when the gate renders that fragment. Host error pages remain available throughout startup.
2. [StartupCoordinator](../Shared.Blazor.Application/Startup/StartupCoordinator.cs) checks immediately. It asks an [IStartupProbe](../Shared.Blazor.Application/Startup/IStartupProbe.cs) for one answer at a time. Another app can supply its own probe and timing in [Program.cs](../MovieApi.Blazor/Program.cs).
3. [MovieApiStartupProbe](../MovieApi.Blazor.Services/MovieApiStartupProbe.cs) treats connection failures and temporary responses such as 503 as waiting. An unexpected response such as 404 fails immediately. Only the readiness check repeats. Leaving the gate cancels pending work.
4. On success the scoped coordinator remembers readiness for this Blazor Server circuit. A full browser reload starts a new circuit. Once the page opens, the movie coordinator handles individual request errors and manual retries as usual.

## Where to start

Open [Movies.razor](Pages/Movies.razor) to see what appears where. Press **F12** on a callback to see which coordinator method runs. Follow the links below when you want to change one thing.

| Question | Where to look |
|---|---|
| What can a control read? | [Contracts/Snapshots](../MovieApi.Blazor.Contracts/Snapshots/) contains immutable records. [IMovieService](../MovieApi.Blazor.Contracts/IMovieService.cs) defines what the page can request. |
| What does the page remember? | [Application/MoviePageState.cs](../MovieApi.Blazor.Application/MoviePageState.cs) holds the shared values. |
| Who changes the state? | [Application/MovieCoordinator.cs](../MovieApi.Blazor.Application/MovieCoordinator.cs) handles actions and requests. |
| What happens inside a control? | [Controls](../MovieApi.Blazor.Controls/) contains Razor controls, their local CSS and browser behavior. |
| Who connects a click to an action? | [Presentation/Pages/Connections](Pages/Connections/) has one file per interactive component. |
| Which template draws the snapshot? | [Presentation/Styles](Styles/) contains templates and their scoped CSS. |
| Where do the colors come from? | [Shared.Blazor.Themes](../Shared.Blazor.Themes/README.md) defines the palettes and shared sizes. [appsettings.json](../MovieApi.Blazor/appsettings.json) picks dark or light. |
| How does a response become a snapshot? | [Services/Mapping](../MovieApi.Blazor.Services/Mapping/) translates API data and formats values. |
| Where do the actual objects come from? | [Program.cs](../MovieApi.Blazor/Program.cs) registers the coordinator and the service implementation. |

### Which projects can see each other?

Each arrow means “has a project reference to”. The host wires the two sides together at runtime.

```mermaid
flowchart TD
    Host[Blazor host] --> Presentation
    Host --> Themes[Shared.Blazor.Themes]
    Host --> Application
    Host --> Services
    Host --> Startup[Shared.Blazor.Application]
    Services --> Startup
    Host --> Contracts
    Presentation --> Application
    Presentation --> Controls
    Presentation --> Contracts
    Presentation --> Shared[Shared.Blazor.Components]
    Controls --> Shared
    Controls --> Contracts
    Application --> Contracts
    Services --> Contracts
    Services --> API[MovieAPI.ApiContracts]
```

[Movies.razor.cs](Pages/Movies.razor.cs) receives a **transient** coordinator. Each page instance gets fresh state, even in the same Blazor Server circuit. The coordinator asks for `IMovieService`. The host supplies the **scoped** [MovieService](../MovieApi.Blazor.Services/MovieService.cs) for the circuit. It keeps no selection, search terms or drafts.

### Follow a shared component

1. [Controls](../MovieApi.Blazor.Controls/MovieApi.Blazor.Controls.csproj) references Shared.Blazor.Components so [MovieDetails](../MovieApi.Blazor.Controls/Movies/MovieDetails.razor) and [MovieForm](../MovieApi.Blazor.Controls/Library/MovieForm.razor) can wrap their own content in [Modal](../Shared.Blazor.Components/Common/Modal.razor). The header and toolbar use [Icon](../Shared.Blazor.Components/Common/Icon.razor) directly.
2. [Presentation](MovieApi.Blazor.Presentation.csproj) also references the shared project. [MovieStyles](Styles/MovieStyles.razor) uses the clock icon and [Movies](Pages/Movies.razor) uses the pager. Both projects import `Shared.Blazor.Components.Common` in their own `_Imports.razor` so they can write `<Icon>` and `<Modal>`.
3. Razor passes the markup inside `<Modal>` as `ChildContent`. The modal draws its close icon, renders that content and calls the supplied `OnClose` callback. MovieDetails forwards it to the page, where [OnDetailsClosed](Pages/Connections/Movies.MovieDetails.cs) tells the coordinator to clear the selection.

The callback travels back to the page at runtime. The shared project only needs Blazor's `EventCallback` type to do that. Its [project file](../Shared.Blazor.Components/Shared.Blazor.Components.csproj) has no MovieAPI or theme project reference. The host supplies theme variables through CSS, with browser color defaults if the host omits them.

### Follow the styling

```mermaid
flowchart TD
    Setting[Theme in appsettings.json] --> App[App.razor]
    App --> Attribute[HTML data-theme attribute]
    App --> Styles[ThemeStyles stylesheet links]
    Attribute --> Palette[Browser selects CSS variables]
    Styles --> Palette
    Palette --> Paint[Browser paints the dialog]
    Layout[MovieStyles template] --> HTML[Dialog contents]
    HTML --> Paint
    Modal[Modal.razor.css] --> Paint
```

Open the [theme walkthrough](../Shared.Blazor.Themes/README.md) to trace a single color. The [page stylesheet](Pages/Movies.razor.css) maps theme values into the shared pager's own variables. The pager keeps its fallback colors when used independently.

### Follow one request

```mermaid
sequenceDiagram
    participant Header as LibraryHeader
    participant Page as Movies.razor
    participant Coordinator as MovieCoordinator
    participant Service as IMovieService
    Header->>Page: SearchChanged(text)
    Page->>Coordinator: SearchAsync(text)
    Coordinator->>Coordinator: Update search and cancel older request
    Coordinator->>Service: GetMoviesAsync(1, search, genre, token)
    Service-->>Coordinator: MovieListSnapshot
    Coordinator->>Coordinator: Keep result if still current
    Page->>Page: Render from Coordinator.State
    Page-->>Header: Updated LibrarySnapshot
```

The same pattern covers genre, view, paging, retry, selection and the shared movie form. The movie list, genres and age options load in parallel. The page cancels pending work on disposal. A control keeps only local interaction details such as an unfinished form field or a failed poster image.

### Follow one age rating

Set **Default minimum age** to 12 in the movie form. Choose **Add country override**, select Sweden and enter 15. Save, then use the **Default ages** menu above the library to try Sweden and Estonia.

```mermaid
flowchart LR
    Picker[Viewing country] --> Coordinator
    Coordinator --> API[MovieAPI]
    API --> Rule{Override for this movie and country?}
    Rule -->|Sweden| SE[15+]
    Rule -->|Estonia or no selection| Default[12+]
    SE --> Snapshot[AgeRatingSnapshot]
    Default --> Snapshot
    Snapshot --> Display[Cards, rows and details]
```

The [toolbar callback](Pages/Connections/Movies.LibraryToolbar.cs) reloads the same page with the chosen viewing country. [MovieAgeRules.Resolve](../MovieAPI.Core/Rules/MovieAgeRules.cs) selects the applicable age. [AgeRatingSnapshot](../MovieApi.Blazor.Contracts/Snapshots/AgeRatingSnapshot.cs) holds the result alongside the saved default and country overrides. The editor always starts from the saved values. Removing Sweden's override makes the next Swedish preview show 12+.

The production country describes where the film was made. The viewing country is a preview choice. It does not verify the viewer's location or age, and the library remains accessible. [API age rating documentation](../MovieAPI/ReadMe.md#movie-age-ratings) covers persistence and validation.

### Edit one movie

1. Open a movie and click **Edit movie**. [OnEditRequested](Pages/Connections/Movies.MovieDetails.cs) tells the coordinator to put the selected movie in `Form.Original`. The form replaces the details dialog and reads the original values once. Opening the form makes no HTTP request.
2. [MovieForm](../MovieApi.Blazor.Controls/Library/MovieForm.razor) keeps the editable fields locally. It splits the original duration into minutes and seconds and uses the actual country value, so a missing country stays blank. **Cancel** drops the draft and shows the unchanged details.
3. **Save changes** passes a [MovieDraft](../MovieApi.Blazor.Contracts/MovieDraft.cs) through [OnSaveRequested](Pages/Connections/Movies.MovieForm.cs). The coordinator takes the ID from the original movie and calls `PUT /api/v2/movies/{id}`. **Add movie** uses the same form without an original, so the coordinator chooses `POST`.
4. An unchanged draft stays open without sending a request. A rejected edit leaves the draft open for correction. A successful edit refreshes the current page with its filters and view intact. A movie can disappear from the results if its new title or genre no longer matches.

The editor updates title, year, duration, genre, production country and age ratings. The API can adjust active reviews when the year changes. It has no version check for simultaneous edits, so a later save can overwrite earlier changes.

### Delete one movie

1. **Delete movie** in the details dialog calls [OnDeleteRequested](Pages/Connections/Movies.MovieDetails.cs). The coordinator keeps the selection and creates a [DeleteMovieSnapshot](../MovieApi.Blazor.Contracts/Snapshots/DeleteMovieSnapshot.cs) with the ID, title and year.
2. [DeleteMovie](../MovieApi.Blazor.Controls/Movies/DeleteMovie.razor) shows the warning from [MovieStyles](Styles/MovieStyles.razor). **Cancel**, Escape and the close button discard the confirmation and restore the details without contacting MovieAPI.
3. **Delete permanently** sends that snapshot through [OnDeleteConfirmed](Pages/Connections/Movies.DeleteMovie.cs). The coordinator accepts only the current confirmation, marks it busy and calls `DELETE /api/v2/movies/{id}` once. The API removes the movie, details, budget and reviews. Actor records remain.
4. On success or a missing movie, the coordinator refreshes the filtered list and goes back a page if needed. Other failures leave the confirmation open for retry or cancellation.

## Start with one card

[Movies.razor](Pages/Movies.razor) is where a movie, a component, its appearance and its click handler meet.

```razor
<MovieCard Snapshot="movie"
           Style="MovieStyles.Poster"
           OnOpen="OnCardOpened" />
```

| What you want to change | Where to look |
|---|---|
| What data every view gets | [MovieSnapshot.cs](../MovieApi.Blazor.Contracts/Snapshots/MovieSnapshot.cs) |
| What the button does | [MovieCard.razor](../MovieApi.Blazor.Controls/Movies/MovieCard.razor) |
| Which fields appear and in what order | [MovieStyles.razor](Styles/MovieStyles.razor) |
| Colors, spacing and type | [MovieStyles.razor.css](Styles/MovieStyles.razor.css) |
| What the page does with a click | [Movies.MovieCard.cs](Pages/Connections/Movies.MovieCard.cs) |

**First experiment** — change `MovieStyles.Poster` to `MovieStyles.Compact` in [Movies.razor](Pages/Movies.razor). The card shows the same movie without artwork. Click it and the same details open.

[MovieService](../MovieApi.Blazor.Services/MovieService.cs) calls [MovieSnapshotMapper.From](../MovieApi.Blazor.Services/Mapping/MovieSnapshotMapper.cs) once for each movie on the incoming page. The card, row and details header reuse that snapshot. The page picks the style where it uses the snapshot, so switching views leaves the data alone.

In the card, `@Style(Snapshot)` means “draw this movie using the chosen template.” A template returns a `RenderFragment`, Blazor's name for a piece of UI. Use `Poster` or `Compact` inside the card button, `Columns` for the table cells and `Summary` for the details header.

## Find the same pattern in the rest of the library

Read each line in [Movies.razor](Pages/Movies.razor) from left to right. The component receives a snapshot, a style and any callbacks it needs.

```razor
<MovieForm @key="form.Original?.Id" Snapshot="form" Style="LibraryStyles.MovieFields"
           OnClose="OnFormCancelled" OnSave="OnSaveRequested" />
```

Try changing just `LibraryStyles.MovieFields` to `LibraryStyles.StackedForm`. Year and minutes now appear on separate lines. The same fields send their values to the same save method.

| Component | Input | Where its layout lives |
|---|---|---|
| Header and toolbar | [LibrarySnapshot](../MovieApi.Blazor.Contracts/Snapshots/LibrarySnapshot.cs) | [LibraryStyles](Styles/LibraryStyles.razor) arranges the search, genre picker and view buttons |
| Add or edit form | [MovieFormSnapshot](../MovieApi.Blazor.Contracts/Snapshots/MovieFormSnapshot.cs) | [LibraryStyles](Styles/LibraryStyles.razor) arranges the form fields |
| Loading, error and empty messages | [NoticeSnapshot](../MovieApi.Blazor.Contracts/Snapshots/NoticeSnapshot.cs) | [LibraryStyles](Styles/LibraryStyles.razor) renders an alert or status and an optional action |
| Details dialog | Selected movie and its [MovieDetailsSnapshot](../MovieApi.Blazor.Contracts/Snapshots/MovieDetailsSnapshot.cs) | [MovieStyles](Styles/MovieStyles.razor) draws the summary and details together |
| Pagination | [PaginationSnapshot](../Shared.Blazor.Components/Paging/PaginationSnapshot.cs) | [PageLayouts](../Shared.Blazor.Components/Paging/PageLayouts.cs) chooses which page numbers fit |

Interactive controls use `@Style(this)`. Here, `this` means the component with its snapshot and wired controls. For example, `@header.SearchBox` places the input that [LibraryHeader](../MovieApi.Blazor.Controls/Library/LibraryHeader.razor) already connected to `SearchChanged`. The movie form keeps unfinished edits local until you save.

The shared pager uses a function that returns page numbers. Change `PageLayouts.AroundCurrent` to `PageLayouts.Compact` to keep just arrows and the current position. In another project, pass the page numbers, busy state and slot limit together as `Snapshot` and the page layout function as `Style`.

## Display a value

Razor prints the string returned by an ordinary C# method. Put the cursor on `Text` or `Duration` and press **F12** to see the rules in [Display.cs](../MovieApi.Blazor.Services/Mapping/Display.cs).

| Razor | With data | When missing |
|---|---|---|
| `Display.Text(movie.Country)` | Sweden | Missing |
| `Display.Text(details.Synopsis, "No synopsis yet.")` | The synopsis | No synopsis yet. |
| `Display.Duration(movie.Duration)` | 6000 seconds becomes 1h 40m | Missing for zero or negative seconds |

Null, empty and whitespace-only text all count as missing. The fallback changes only what is displayed. The API data stays the same. Use `@if` when the UI itself changes, such as showing a retry button after a failed request.

Changing the country fallback in [MovieSnapshotMapper.cs](../MovieApi.Blazor.Services/Mapping/MovieSnapshotMapper.cs) to `Display.Text(movie.Country, "Unknown country")` changes the table and details together. To change the default for every view, edit `Display.Missing`.

## Follow a click in Visual Studio

Start in [Movies.razor](Pages/Movies.razor). It shows the order of the components, the values each one receives and the names of the methods that handle its events. Put your cursor on a handler such as `OnCardOpened` and press **F12** to go straight to the method.

The C# compiler combines every `partial class Movies` below into one class. The page has a single copy of each field. [Movies.razor.cs](Pages/Movies.razor.cs) receives the coordinator and manages the page lifetime.

| Component in the layout | File for its events | Effect on the page |
|---|---|---|
| LibraryHeader | [Movies.LibraryHeader.cs](Pages/Connections/Movies.LibraryHeader.cs) | Search from page one or open the add form |
| LibraryToolbar | [Movies.LibraryToolbar.cs](Pages/Connections/Movies.LibraryToolbar.cs) | Filter by genre or switch views |
| LibraryNotice | [Movies.LibraryNotice.cs](Pages/Connections/Movies.LibraryNotice.cs) | Retry a request or clear filters |
| MovieCard | [Movies.MovieCard.cs](Pages/Connections/Movies.MovieCard.cs) | Select the movie from the grid |
| MovieRow | [Movies.MovieRow.cs](Pages/Connections/Movies.MovieRow.cs) | Select the movie from the table |
| Pagination | [Movies.Pagination.cs](Pages/Connections/Movies.Pagination.cs) | Request the chosen page |
| MovieDetails | [Movies.MovieDetails.cs](Pages/Connections/Movies.MovieDetails.cs) | Edit, request deletion or close details |
| DeleteMovie | [Movies.DeleteMovie.cs](Pages/Connections/Movies.DeleteMovie.cs) | Cancel or confirm deletion |
| MovieForm | [Movies.MovieForm.cs](Pages/Connections/Movies.MovieForm.cs) | Cancel or save the draft |

## Select and close a movie

Each page receives its own [MovieCoordinator](../MovieApi.Blazor.Application/MovieCoordinator.cs). Its [MoviePageState](../MovieApi.Blazor.Application/MoviePageState.cs) remembers the selection alongside the other page values.

| Action | `Coordinator.State.SelectedMovie` | What you see |
|---|---|---|
| Land on the page | `null` | Library |
| Click Lost in Time | The existing movie snapshot and `Full` | Library with a details dialog |
| Click Close or press Escape | `null` | Same library again |

1. In [MovieCard.razor](../MovieApi.Blazor.Controls/Movies/MovieCard.razor), `OnOpen.InvokeAsync(Snapshot)` hands the clicked movie back to the page. A table row does the same.
2. Both handlers call [SelectMovie](../MovieApi.Blazor.Application/MovieCoordinator.cs). Read `state => state with { ... }` as “take the current page state and make a new one with this change.” The new selection points to the movie already in the list.
3. Set a breakpoint on `State = next` in [MovieCoordinator.cs](../MovieApi.Blazor.Application/MovieCoordinator.cs). Compare `State.SelectedMovie` and `next.SelectedMovie`, then press **F5**. The coordinator stores the new value. The page event triggers the render.
4. Blazor schedules a render because the page handled an event. [Movies.razor](Pages/Movies.razor) reads the selection again. Its `@if (selected is not null)` includes the dialog. [MovieStyles.SummaryFor](Styles/MovieStyles.razor) chooses the header.
5. Press **Escape**. [The modal](../Shared.Blazor.Components/Common/Modal.razor.js) sends the same click as the Close button. At the same breakpoint, the old state has a movie and the new one has `null`. Continue and the dialog disappears.

```mermaid
sequenceDiagram
    participant Card as MovieCard or MovieRow
    participant Page as Movies.razor
    participant Coordinator as MovieCoordinator
    participant Details as MovieDetails
    Card->>Page: OnOpen.InvokeAsync(Snapshot)
    Page->>Coordinator: SelectMovie updates the selection
    Page->>Page: Render with the new state
    Page->>Details: Show selected movie and style
    Details->>Page: OnClose (Close or Escape)
    Page->>Coordinator: OnDetailsClosed sets selection to null
    Page->>Page: Render without the dialog
```

**Try one change.** In [Movies.MovieRow.cs](Pages/Connections/Movies.MovieRow.cs), replace `MovieDetailsStyle.Full` with `MovieDetailsStyle.Compact`. Open the same movie from the table and the grid. The table now opens a text-only header. The grid still shows the poster. Both use the same synopsis, cast and reviews.

## What appears where

```mermaid
flowchart TD
    Page[Movies.razor] --> Header[LibraryHeader]
    Page --> Toolbar[LibraryToolbar]
    Page --> Notice[LibraryNotice]
    Page --> Grid[MovieGrid]
    Grid --> Card[MovieCard]
    Card --> CardStyle[MovieStyles.Poster]
    CardStyle --> Poster[MoviePoster]
    Page --> Table[MovieTable]
    Table --> Row[MovieRow]
    Row --> Columns[MovieStyles.Columns]
    Page --> Pager[Pagination]
    Pager --> Slots[SlotSizer]
    Page --> Details[MovieDetails]
    Details --> Choice[MovieStyles.SummaryFor]
    Choice --> Summary[MovieStyles.Summary]
    Choice --> Compact[MovieStyles.CompactSummary]
    Details --> Body[MovieStyles.Details]
    Summary --> Poster
    Page --> Form[MovieForm]
    Page --> Delete[DeleteMovie]
    Delete --> Modal
    Details --> Modal
    Form --> Modal
    Modal --> Icon
    Header --> Icon
    Toolbar --> Icon
    CardStyle --> Icon
```

Try moving `@movie.Runtime` next to the title in the `Poster` template in [MovieStyles.razor](Styles/MovieStyles.razor). The table keeps its own layout.

`MovieGrid` and `MovieTable` are layout containers. Their `@ChildContent` is the markup between their opening and closing tags in `Movies.razor`. The page supplies the card and row callbacks directly.

The list request includes the synopsis, cast and reviews for the current page. MovieAPI batches these lookups. Opening a card or row displays `Snapshot.Details` without another MovieAPI request. This makes the list response larger and keeps the details consistent with that page. Reload the page to see changes made elsewhere.

Search waits 250 milliseconds after typing and cancels superseded requests. The server applies `search` and `genre` before paging. The original `title` query still matches an exact title. Changing the view reuses the loaded page. The shared pager measures its container and only reports changes to the number of slots.

## Check the boundaries

From the repository root, run `dotnet run --file tools/CheckFrontend.cs`. It checks project dependencies and startup behavior with a simulated HTTP service. It also checks selection, stale requests, retry and saving against an in-memory implementation of `IMovieService`. Run `dotnet run --file tools/CheckMovieStyles.cs` for component rendering and `dotnet run --file tools/CheckDisplay.cs` for formatting.

## Posters

1. SQL Server stores an optional relative path on `MovieMetadata.PosterPath`, for example `posters/lost-in-time.png`. On an existing database the EF migration fills paths once for known unique demo titles. New demo rows get their path from the seed data.
2. MovieAPI serves [poster files](../MovieAPI/wwwroot/posters/) and returns the path in `posterUrl` on v2 list and lookup responses.
3. [MovieService](../MovieApi.Blazor.Services/MovieService.cs) resolves the URL against the configured API base address. The browser needs to be able to reach that address.
4. [MoviePoster](../MovieApi.Blazor.Controls/Movies/MoviePoster.razor) displays the image or a title card if the file or path is missing. Creating a movie currently saves metadata only.

For a new local database apply migrations before starting the API. From the repository root run `dotnet ef database update --project MovieAPI.Data --startup-project MovieAPI`.

[Poster art and generation prompt](../MovieAPI/Documentation/PosterArt.md)
