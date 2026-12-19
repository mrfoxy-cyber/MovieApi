namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private const int MaxPaginationSlots = 9;

    private Task OnPageChanged(int page) => Coordinator.GoToPageAsync(page);
}
