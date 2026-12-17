using System.Diagnostics;
using MovieAPI.Contracts.Diagnostics;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Core.Models;

namespace MovieAPI.BackgroundServices;

/// <summary>The scheduled worker refreshes review visibility after calendar changes and writes made outside the unit of work.</summary>
/// <remarks>
/// A movie can cross the age threshold without anyone editing it. The worker checks the schedule
/// at startup and after each wait. Each run gets a fresh scope so the previous transaction and tracked
/// reviews are released before the worker sleeps. Normal API writes refresh affected movies immediately.
/// </remarks>
public sealed class ReviewRefreshService(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<ReviewRefreshService> logger) : BackgroundService
{
    /// <summary>Read the interval even when automatic refresh is paused so a later wake-up can detect reactivation.</summary>
    /// <remarks>
    /// There is no polling between runs. Schedule changes take effect at the next wake-up or restart.
    /// If a run fails, the worker logs the error and waits the last successful interval, or the default
    /// of 10 minutes before the first success. A paused or failing worker can leave stale visibility
    /// until another relevant save or refresh.
    /// </remarks>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(BusinessRuleSettings.DefaultReviewRefreshIntervalMinutes);
        while (!stoppingToken.IsCancellationRequested)
        {
            using var activity = new Activity(nameof(ReviewRefreshService)).Start();
            var start = Stopwatch.GetTimestamp();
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
                var entry = new OperationLog("Scheduled review refresh failed", "Worker", nameof(ReviewRefreshService),
                    nameof(IUnitOfwork.RunScheduledReviewRefreshAsync), "Failed", Stopwatch.GetElapsedTime(start).TotalMilliseconds)
                {
                    { "ExceptionType", error.GetType().Name },
                    { "RetryAfterMinutes", interval.TotalMinutes }
                };
                logger.Log(LogLevel.Error, new EventId(3000, "Worker"), entry, error, OperationLog.Format);
            }

            activity.Stop();
            await WaitForNextRunAsync(interval, stoppingToken);
        }
    }

    /// <summary>Split waits that exceed the timer's maximum delay into cancellable pieces without extra database reads.</summary>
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
