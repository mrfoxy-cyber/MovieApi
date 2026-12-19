using MovieApi.Blazor.Contracts;

namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private void OnAddCancelled() => Coordinator.CloseAddMovie();

    private Task OnSaveRequested(NewMovie movie) => Coordinator.SaveMovieAsync(movie);
}
