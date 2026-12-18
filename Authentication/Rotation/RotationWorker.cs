using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Authentication.Rotation;

internal sealed class RotationWorker(KeyRotation rotation, TimeSpan interval, TimeProvider clock,
    ILogger<RotationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = clock.GetTimestamp();
        RotationStatus? last = null;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
        do
        {
            if (clock.GetElapsedTime(started) >= interval && rotation.Begin())
                started = clock.GetTimestamp();
            var status = rotation.Status();
            if (last?.ActiveKid != status.ActiveKid || last.PendingKid != status.PendingKid ||
                last.Members != status.Members || !last.WaitingFor.SequenceEqual(status.WaitingFor))
            {
                logger.LogInformation("Signing with {Active}. Next: {Next}. Members: {Count}. Waiting for: {Waiting}",
                    status.ActiveKid, status.PendingKid, status.Members, string.Join(", ", status.WaitingFor));
                last = status;
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
