using MovieApi.Blazor.Contracts.Snapshots;

namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies
{
    private void OnCardOpened(MovieSnapshot movie) => Coordinator.SelectMovie(movie, MovieDetailsStyle.Full);
}
