namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private Task OnSearchChanged(string value) => Coordinator.SearchAsync(value);

    private void OnAddRequested() => Coordinator.OpenAddMovie();
}
