using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;

namespace MovieAPI.BackgroundServices;

/// <summary>Reconciles calendar changes and writes made outside the unit of work.</summary>
public sealed class ReviewRefreshService(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<ReviewRefreshService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(BusinessRuleSettings.DefaultReviewRefreshIntervalMinutes);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                // BR-003 start
                var work = scope.ServiceProvider.GetRequiredService<IUnitOfwork>();
                interval = await work.RunScheduledReviewRefreshAsync(stoppingToken);
                // BR-003 finish
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                logger.LogError(error, "Review refresh failed. Retrying in {Minutes} minutes.", interval.TotalMinutes);
            }

            await WaitForNextRunAsync(interval, stoppingToken);
        }
    }

    private async Task WaitForNextRunAsync(TimeSpan remaining, CancellationToken stoppingToken)
    {
        // A single timer supports just under 50 days. Longer waits need no extra database reads.
        var maxDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1);
        while (remaining > maxDelay)
        {
            await Task.Delay(maxDelay, clock, stoppingToken);
            remaining -= maxDelay;
        }
        await Task.Delay(remaining, clock, stoppingToken);
    }
}
