using Microsoft.AspNetCore.Components;
using MovieApi.Blazor.Application;

namespace MovieApi.Blazor.Presentation.Pages;

public partial class Movies : IDisposable
{
    [Inject] private MovieCoordinator Coordinator { get; set; } = default!;
    private readonly CancellationTokenSource lifetime = new();

    protected override Task OnInitializedAsync() => Coordinator.InitializeAsync(lifetime.Token);

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
