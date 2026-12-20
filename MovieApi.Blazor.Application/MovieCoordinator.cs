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
        return Task.WhenAll(LoadGenresAsync(), LoadAgeOptionsAsync(), LoadMoviesAsync(1));
    }

    public void SelectMovie(MovieSnapshot movie, MovieDetailsStyle style)
    {
        if (State.DeleteConfirmation is not null) return;
        Update(state => state with { SelectedMovie = new SelectedMovieSnapshot(movie, style), Form = null });
    }

    public void CloseMovie()
    {
        if (State.DeleteConfirmation is null) Update(state => state with { SelectedMovie = null });
    }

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

    public Task PreviewCountryAsync(string countryCode)
    {
        var page = State.Movies?.CurrentPage ?? 1;
        Update(state => state with { ViewingCountry = countryCode, Movies = null });
        return LoadMoviesAsync(page);
    }

    public Task ClearFiltersAsync()
    {
        Update(state => state with { Search = "", Genre = "" });
        return LoadMoviesAsync(1);
    }

    public void OpenAddMovie()
    {
        if (State.DeleteConfirmation is not null) return;
        if (State.AgeOptions is not { } options || State.Genres.IsEmpty) return;
        Update(state => state with { Form = new MovieFormSnapshot(state.Genres, options), SelectedMovie = null });
    }

    public void EditSelectedMovie()
    {
        if (State.SelectedMovie is not { } selected || State.Form is not null ||
            State.DeleteConfirmation is not null || State.Genres.IsEmpty || State.AgeOptions is not { } options) return;
        // Keep the selection so cancelling returns to the original details.
        Update(state => state with { Form = new MovieFormSnapshot(state.Genres, options, selected.Movie) });
    }

    public void CloseForm()
    {
        if (State.Form is { Saving: false }) Update(state => state with { Form = null });
    }

    public async Task SaveMovieAsync(MovieDraft movie)
    {
        if (State.Form is not { Saving: false } form) return;
        if (form.Original is { } source && movie.Title == source.Title.Trim() &&
            movie.Year == source.Year && movie.DurationSeconds == source.DurationSeconds &&
            movie.GenreId == source.GenreId && (movie.Country ?? "") == (source.CountryValue?.Trim() ?? "") &&
            movie.DefaultMinimumAge == source.Rating.DefaultMinimumAge &&
            movie.AgeOverrides.SequenceEqual(source.Rating.Overrides))
        {
            Update(state => state with { Form = form with { Error = "No changes yet. Edit a field or choose Cancel." } });
            return;
        }

        var pending = form with { Saving = true, Error = null };
        Update(state => state with { Form = pending });

        var result = form.Original is { } original
            ? await service.UpdateAsync(original.Id, movie, pageLifetime)
            : await service.CreateAsync(movie, pageLifetime);
        if (pageLifetime.IsCancellationRequested || !ReferenceEquals(State.Form, pending)) return;

        if (!result.Succeeded)
        {
            Update(state => state with { Form = form with { Error = result.Message } });
            return;
        }

        if (form.Original is null)
        {
            Update(state => state with { Form = null, Search = movie.Title, Genre = "" });
            await LoadMoviesAsync(1);
            return;
        }

        var notice = $"Saved changes to {movie.Title}.";
        if (result.Message is not null) notice += $" {result.Message}";
        await RefreshLibraryAsync(notice);
    }

    public void RequestDelete()
    {
        if (State.SelectedMovie is not { } selected || State.Form is not null || State.DeleteConfirmation is not null) return;
        var movie = selected.Movie;
        Update(state => state with { DeleteConfirmation = new(movie.Id, movie.Title, movie.Year, movie.Rating.DefaultMinimumAge) });
    }

    public void CancelDelete()
    {
        if (State.DeleteConfirmation is { Deleting: false })
            Update(state => state with { DeleteConfirmation = null });
    }

    public async Task ConfirmDeleteAsync(DeleteMovieSnapshot confirmation)
    {
        // A late click from an older dialog must never delete the next selection.
        if (!ReferenceEquals(State.DeleteConfirmation, confirmation) || confirmation.Deleting) return;
        var pending = confirmation with { Deleting = true, Error = null };
        Update(state => state with { DeleteConfirmation = pending });
        var result = await service.DeleteAsync(pending.Id, pageLifetime);
        if (pageLifetime.IsCancellationRequested || !ReferenceEquals(State.DeleteConfirmation, pending)) return;

        if (result == DeleteMovieResult.Failed)
        {
            var error = "Couldn't confirm deletion. Try again or cancel and refresh the library.";
            Update(state => state with { DeleteConfirmation = confirmation with { Error = error } });
            return;
        }

        await RefreshLibraryAsync(result == DeleteMovieResult.Deleted
            ? $"Deleted {pending.Title}."
            : $"{pending.Title} was already missing from the library.");
    }

    private Task RefreshLibraryAsync(string notice)
    {
        var page = State.Movies?.CurrentPage ?? 1;
        Update(state => state with { Form = null, DeleteConfirmation = null, SelectedMovie = null, Movies = null });
        return LoadMoviesAsync(page, notice: notice);
    }

    public async Task LoadAgeOptionsAsync()
    {
        Update(state => state with { AgeOptionsFailed = false });
        try
        {
            var options = await service.GetAgeOptionsAsync(pageLifetime);
            if (!pageLifetime.IsCancellationRequested)
                Update(state => state with { AgeOptions = options });
        }
        catch (Exception ex) when (ex is MovieLoadException or OperationCanceledException)
        {
            if (!pageLifetime.IsCancellationRequested)
                Update(state => state with { AgeOptionsFailed = true });
        }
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

    private async Task LoadMoviesAsync(int page, int delayMilliseconds = 0, string? notice = null)
    {
        activeRequest?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(pageLifetime);
        activeRequest = request;
        Update(state => state with { Loading = true, FailedPage = null, LibraryNotice = notice });
        try
        {
            if (delayMilliseconds > 0) await Task.Delay(delayMilliseconds, request.Token);
            var movies = await service.GetMoviesAsync(page, State.Search, State.Genre, State.ViewingCountry, request.Token);
            // Editing or deleting can remove the last match on a filtered page.
            if (!request.IsCancellationRequested && movies.TotalPages > 0 && page > movies.TotalPages)
            {
                page = movies.TotalPages;
                movies = await service.GetMoviesAsync(page, State.Search, State.Genre, State.ViewingCountry, request.Token);
            }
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
