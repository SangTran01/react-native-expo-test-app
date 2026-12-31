using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Go;
using CommuteGuardian.Api.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommuteGuardian.Api.Alerts;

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
            // At the same time, so that one agency being slow doesn't hold up the other for long.
            var ttc = PollAsync(Agencies.Ttc, status, ReadTtcAsync, stoppingToken);
            var go = status.Go is { } goStatus ? PollAsync(Agencies.Go, goStatus, ReadGoAsync, stoppingToken) : Task.FromResult(false);
            await Task.WhenAll(ttc, go);

            var current = new List<string>();
            if (await ttc)
            {
                current.Add(Agencies.Ttc);
            }

            if (await go)
            {
                current.Add(Agencies.Go);
            }

            await NotifyAsync(current, stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private static async Task<IReadOnlyCollection<TransitAlert>> ReadTtcAsync(IServiceProvider services, CancellationToken stoppingToken) =>
        await services.GetRequiredService<TtcFeedClient>().GetAlertsAsync(stoppingToken);

    private async Task<IReadOnlyCollection<TransitAlert>> ReadGoAsync(IServiceProvider services, CancellationToken stoppingToken)
    {
        var messages = services.GetRequiredService<GoClient>().GetServiceAlertsAsync(stoppingToken);
        var snapshot = await services.GetRequiredService<GoTrains>().GetSnapshotAsync(stoppingToken);
        var notices = (await messages).Select(GoAlerts.FromMessage).ToList();
        if (snapshot is null || notices.Count == 0)
        {
            throw new InvalidDataException("GO's data was incomplete.");
        }

        var openIds = await services.GetRequiredService<AppDbContext>().Alerts
            .Where(alert => alert.Agency == Agencies.Go && alert.ClearedAt == null)
            .Select(alert => alert.SourceId)
            .ToHashSetAsync(stoppingToken);
        return [.. notices, .. GoAlerts.FromSnapshot(snapshot, openIds, clock.GetTorontoNow())];
    }

    private async Task<bool> PollAsync(
        string agency,
        AgencyStatus agencyStatus,
        Func<IServiceProvider, CancellationToken, Task<IReadOnlyCollection<TransitAlert>>> readAsync,
        CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var alerts = await readAsync(scope.ServiceProvider, stoppingToken);

            // There are always some notices. Treat an empty list as a fault at the
            // source, so it doesn't mark every open alert as cleared.
            if (alerts.Count == 0)
            {
                throw new InvalidDataException("There were no alerts.");
            }

            var result = await scope.ServiceProvider.GetRequiredService<AlertRecorder>()
                .RecordAsync(alerts, clock.GetUtcNow().UtcDateTime, agency, stoppingToken);
            agencyStatus.LastSuccessAt = clock.GetUtcNow().UtcDateTime;
            logger.LogInformation(
                "Read {Count} {Agency} alerts: {Opened} opened, {Updated} updated, {Cleared} cleared",
                alerts.Count, agency, result.Opened, result.Updated, result.Cleared);
            return true;
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // Keep polling: one bad read must not stop the service.
            agencyStatus.LastFailureAt = clock.GetUtcNow().UtcDateTime;
            logger.LogError(exception, "Could not record {Agency} alerts; trying again at the next interval", agency);
            return false;
        }
    }

    private async Task NotifyAsync(IReadOnlyCollection<string> currentAgencies, CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<CommuteNotifier>().RunAsync(currentAgencies, stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not send every notification; trying again at the next interval");
        }
    }
}
