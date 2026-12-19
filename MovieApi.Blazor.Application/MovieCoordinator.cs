using MovieApi.Blazor.Contracts;
using MovieApi.Blazor.Contracts.Snapshots;

namespace MovieApi.Blazor.Application;

// The host creates one coordinator for each Movies page.
public sealed class MovieCoordinator(IMovieService service)
{
    public MoviePageState State { get; private set; } = new();
    private CancellationToken pageLifetime;
    private CancellationTokenSource? activeRequest;

    private void Update(Func<MoviePageState, MoviePageState> change)
    {
        var next = change(State);
        State = next;
    }

    public Task InitializeAsync(CancellationToken lifetime)
    {
        pageLifetime = lifetime;
        return Task.WhenAll(LoadGenresAsync(), LoadMoviesAsync(1));
    }

    public void SelectMovie(MovieSnapshot movie, MovieDetailsStyle style) =>
        Update(state => state with { SelectedMovie = new SelectedMovieSnapshot(movie, style), AddMovie = null });

    public void CloseMovie() => Update(state => state with { SelectedMovie = null });

    public void SetListView(bool showList) => Update(state => state with { ListView = showList });

    public Task SearchAsync(string search)
    {
        Update(state => state with { Search = search });
        return LoadMoviesAsync(1, delayMilliseconds: 250);
    }

    public Task FilterByGenreAsync(string genre)
    {
        Update(state => state with { Genre = genre });
        return LoadMoviesAsync(1);
    }

    public Task ClearFiltersAsync()
    {
        Update(state => state with { Search = "", Genre = "" });
        return LoadMoviesAsync(1);
    }

    public void OpenAddMovie() => Update(state => state with
    {
        AddMovie = new AddMovieSnapshot(state.Genres),
        SelectedMovie = null
    });

    public void CloseAddMovie() => Update(state => state with { AddMovie = null });

    public async Task SaveMovieAsync(NewMovie movie)
    {
        if (State.AddMovie is not { Saving: false } form) return;
        var pending = form with { Saving = true, Error = null };
        Update(state => state with { AddMovie = pending });

        var result = await service.CreateAsync(movie, pageLifetime);
        if (pageLifetime.IsCancellationRequested || State.AddMovie != pending) return;

        if (result != SaveMovieResult.Saved)
        {
            var message = result == SaveMovieResult.DuplicateTitle
                ? "A movie with that title already exists."
                : "Couldn't save the movie. Check the fields and your connection.";
            Update(state => state with { AddMovie = form with { Error = message } });
            return;
        }

        Update(state => state with { AddMovie = null, Search = movie.Title, Genre = "" });
        await LoadMoviesAsync(1);
    }

    public async Task LoadGenresAsync()
    {
        Update(state => state with { GenresFailed = false });
        try
        {
            var genres = await service.GetGenresAsync(pageLifetime);
            if (!pageLifetime.IsCancellationRequested)
                Update(state => state with { Genres = genres });
        }
        catch (Exception ex) when (ex is MovieLoadException or OperationCanceledException)
        {
            if (!pageLifetime.IsCancellationRequested)
                Update(state => state with { GenresFailed = true });
        }
    }

    public Task RetryPageAsync() => State.FailedPage is int page ? LoadMoviesAsync(page) : Task.CompletedTask;

    public Task GoToPageAsync(int page) => LoadMoviesAsync(page);

    private async Task LoadMoviesAsync(int page, int delayMilliseconds = 0)
    {
        activeRequest?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(pageLifetime);
        activeRequest = request;
        Update(state => state with { Loading = true, FailedPage = null });
        try
        {
            if (delayMilliseconds > 0) await Task.Delay(delayMilliseconds, request.Token);
            var movies = await service.GetMoviesAsync(page, State.Search, State.Genre, request.Token);
            // An older request may finish after a new search has started.
            if (!request.IsCancellationRequested)
                Update(state => state with { Movies = movies });
        }
        catch (Exception ex) when (ex is MovieLoadException or OperationCanceledException)
        {
            if (!request.IsCancellationRequested)
                Update(state => state with { FailedPage = page });
        }
        finally
        {
            if (activeRequest == request)
            {
                activeRequest = null;
                Update(state => state with { Loading = false });
            }
        }
    }
}
