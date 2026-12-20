namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private Task RetryGenresAsync() => Coordinator.LoadGenresAsync();

    private Task RetryAgeOptionsAsync() => Coordinator.LoadAgeOptionsAsync();

    private Task RetryPageAsync() => Coordinator.RetryPageAsync();

    private Task ClearFiltersAsync() => Coordinator.ClearFiltersAsync();
}
