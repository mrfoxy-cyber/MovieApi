using MovieApi.Blazor.Contracts;

namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private void OnFormCancelled() => Coordinator.CloseForm();

    private Task OnSaveRequested(MovieDraft movie) => Coordinator.SaveMovieAsync(movie);
}
