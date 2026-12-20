using MovieApi.Blazor.Contracts.Snapshots;

namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private void OnDeleteCancelled() => Coordinator.CancelDelete();

    private Task OnDeleteConfirmed(DeleteMovieSnapshot confirmation) => Coordinator.ConfirmDeleteAsync(confirmation);
}
