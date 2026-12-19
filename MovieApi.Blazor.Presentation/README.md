# Movie library

Run MovieAPI and MovieApi.Blazor together using their HTTPS profiles. Both `/` and `/movies` open [Movies.razor](Pages/Movies.razor).

## Where to experiment

```mermaid
flowchart TD
    Page[Movies.razor] --> Header[LibraryHeader]
    Page --> Toolbar[LibraryToolbar]
    Page --> Grid[MovieGrid]
    Grid --> Card[MovieCard]
    Card --> Poster[MoviePoster]
    Page --> Table[MovieTable]
    Table --> Row[MovieRow]
    Page --> Pager[Pagination]
    Pager --> Slots[SlotSizer]
    Page --> Details[MovieDetails]
    Details --> Poster
    Page --> Form[AddMovie]
    Details --> Modal
    Form --> Modal
```

Try moving the runtime from the poster to the title in [MovieCard.razor](Movies/MovieCard.razor). The table has its own layout. Both views use [MovieRuntime](Movies/MovieRuntime.razor) to display seconds as hours and minutes.

The page owns the selected movie, filters, current results and view. Parameters flow down and callbacks flow up. For example, clicking a card passes its movie to `OpenMovie`. The page sets `selected`, so Blazor renders the details dialog and requests the synopsis, cast and reviews for that ID. Closing it clears `selected`. The current page stays in memory.

Search waits 250 milliseconds after typing and cancels superseded requests. The server applies `search` and `genre` before paging. The original `title` query still matches an exact title. Changing the view reuses the loaded page. The shared pager measures its container and only reports changes to the number of slots.

## Posters

1. SQL Server stores an optional relative path on `MovieMetadata.PosterPath`, for example `posters/lost-in-time.png`. On an existing database the EF migration fills paths once for known unique demo titles. New demo rows get their path from the seed data.
2. MovieAPI serves [poster files](../MovieAPI/wwwroot/posters/) and returns the path in `posterUrl` on v2 list and lookup responses.
3. [MovieService](../MovieApi.Blazor.Services/MovieService.cs) resolves the URL against the configured API base address. The browser needs to be able to reach that address.
4. [MoviePoster](Movies/MoviePoster.razor) displays the image or a title card if the file or path is missing. Creating a movie currently saves metadata only.

For a new local database apply migrations before starting the API. From the repository root run `dotnet ef database update --project MovieAPI.Data --startup-project MovieAPI`.

[Poster art and generation prompt](../MovieAPI/Documentation/PosterArt.md)
