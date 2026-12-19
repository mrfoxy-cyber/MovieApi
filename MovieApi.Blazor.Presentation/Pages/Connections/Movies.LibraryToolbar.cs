namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private Task OnGenreChanged(string value) => Coordinator.FilterByGenreAsync(value);

    private void OnListViewChanged(bool showList) => Coordinator.SetListView(showList);
}
