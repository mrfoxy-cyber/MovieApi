namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private void OnDetailsClosed() => Coordinator.CloseMovie();
}
