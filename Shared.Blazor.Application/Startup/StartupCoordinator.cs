namespace Shared.Blazor.Application.Startup;

public enum StartupState { Starting, Waiting, Ready, Failed }

public sealed record StartupOptions(TimeSpan Timeout, TimeSpan PollInterval);

// One coordinator per interactive session. A successful check lasts for the session.
public sealed class StartupCoordinator(IStartupProbe probe, StartupOptions options)
{
    private Task? activeCheck;
    public StartupState State { get; private set; } = StartupState.Starting;

    public async Task StartAsync(CancellationToken lifetime)
    {
        // A replacement gate may mount while the previous one is still cancelling.
        if (activeCheck is { IsCompleted: false })
        {
            await activeCheck;
            if (State != StartupState.Starting) return;
        }

        if (State == StartupState.Ready || lifetime.IsCancellationRequested) return;
        activeCheck = WaitForReadinessAsync(lifetime);
        await activeCheck;
    }

    private async Task WaitForReadinessAsync(CancellationToken lifetime)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Timeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.PollInterval, TimeSpan.Zero);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        deadline.CancelAfter(options.Timeout);
        State = StartupState.Waiting;
        try
        {
            while (true)
            {
                var result = await probe.CheckAsync(deadline.Token);
                deadline.Token.ThrowIfCancellationRequested();
                if (result != Readiness.Waiting)
                {
                    State = result == Readiness.Ready ? StartupState.Ready : StartupState.Failed;
                    return;
                }

                await Task.Delay(options.PollInterval, deadline.Token);
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            State = lifetime.IsCancellationRequested ? StartupState.Starting : StartupState.Failed;
        }
    }
}
