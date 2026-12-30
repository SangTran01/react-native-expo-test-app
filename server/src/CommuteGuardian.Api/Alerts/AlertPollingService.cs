using CommuteGuardian.Api.Notifications;
using Microsoft.Extensions.Options;

namespace CommuteGuardian.Api.Alerts;

/// <summary>When the feed was last read, for the health endpoint.</summary>
public sealed class PollStatus
{
    public DateTime? LastSuccessAt { get; set; }

    public DateTime? LastFailureAt { get; set; }
}

public sealed class AlertPollingService(
    IServiceScopeFactory scopes,
    IOptions<TtcFeedOptions> options,
    PollStatus status,
    TimeProvider clock,
    ILogger<AlertPollingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollInterval, clock);
        do
        {
            // Notifications rely on current alerts, so skip them after a failed read.
            if (await PollAsync(stoppingToken))
            {
                await NotifyAsync(stoppingToken);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<bool> PollAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var alerts = await scope.ServiceProvider.GetRequiredService<TtcFeedClient>().GetAlertsAsync(stoppingToken);

            // The combined feed always carries some notices. Treat an empty one as a
            // fault at the source, so it doesn't mark every open alert as cleared.
            if (alerts.Count == 0)
            {
                throw new InvalidDataException("The TTC feed contained no alerts.");
            }

            var result = await scope.ServiceProvider.GetRequiredService<AlertRecorder>()
                .RecordAsync(alerts, clock.GetUtcNow().UtcDateTime, stoppingToken);
            status.LastSuccessAt = clock.GetUtcNow().UtcDateTime;
            logger.LogInformation(
                "Read {Count} TTC alerts: {Opened} opened, {Updated} updated, {Cleared} cleared",
                alerts.Count, result.Opened, result.Updated, result.Cleared);
            return true;
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // Keep polling: one bad read must not stop the service.
            status.LastFailureAt = clock.GetUtcNow().UtcDateTime;
            logger.LogError(exception, "Could not record TTC alerts; trying again at the next interval");
            return false;
        }
    }

    private async Task NotifyAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<CommuteNotifier>().RunAsync(stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not send every notification; trying again at the next interval");
        }
    }
}
