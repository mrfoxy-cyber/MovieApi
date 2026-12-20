namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private void OnEditRequested() => Coordinator.EditSelectedMovie();

    private void OnDetailsClosed() => Coordinator.CloseMovie();
}
