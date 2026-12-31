using System.Collections.Concurrent;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Reports;

namespace CommuteGuardian.Api.Notifications;

/// <summary>Sends what people would get on a bad day, with made-up times, to show how the app works.</summary>
public sealed class DemoSender(
    IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock, IHostApplicationLifetime lifetime,
    ILogger<DemoSender> logger)
{
    // Long enough to lock the phone first, and to read each one.
    private readonly TimeSpan _pause = configuration.GetValue("Demo:Pause", TimeSpan.FromSeconds(12));

    private readonly ConcurrentDictionary<string, bool> _running = [];

    /// <summary>Starts sending in the background. Returns how many will come, or null if a demo is running already.</summary>
    public int? Start(Commute commute, PushDevice device)
    {
        if (!_running.TryAdd(device.DeviceHash, true))
        {
            return null;
        }

        var texts = CreateTexts(commute, clock.GetTorontoNow());
        _ = SendAsync(texts, device, lifetime.ApplicationStopping);
        return texts.Count;
    }

    /// <summary>Tells a story about this commute: a reminder, a delay before leaving, and a longer one at the stop.</summary>
    public static List<NotificationText> CreateTexts(Commute commute, DateTime localNow)
    {
        var first = commute.Lines[0];
        var walk = commute.Arrival?.WalkMinutes ?? 4;
        var ride = commute.Arrival?.RideMinutes ?? 10;
        var rest = commute.Arrival?.RestMinutes ?? 10;
        var now = localNow.AddTicks(-(localNow.Ticks % TimeSpan.TicksPerMinute));
        var leaveAt = now.AddMinutes(10);
        var dueAt = leaveAt.AddMinutes(walk + 2);
        var arriveAt = dueAt.AddMinutes(ride + rest);
        var demo = new Commute
        {
            DeviceHash = commute.DeviceHash,
            Name = $"Demo · {commute.Name}",
            Lines = commute.Lines,
            Days = commute.Days,
            LeaveFrom = TimeOnly.FromDateTime(leaveAt),
            LeaveUntil = TimeOnly.FromDateTime(leaveAt.AddMinutes(30)),
            Arrival = new ArrivalPlan
            {
                ArriveBy = TimeOnly.FromDateTime(arriveAt.AddMinutes(5)), WalkMinutes = walk, RideMinutes = ride, RestMinutes = rest,
            },
            Enabled = true,
            CreatedAt = commute.CreatedAt,
        };
        var coverage = new Coverage([Agencies.Ttc, Agencies.Go], [Agencies.Ttc, Agencies.Go]);
        List<NotifiedProblem> problems =
            [new() { AlertId = 0, LineId = first.LineId, Summary = "Delays due to a signal problem.", Severity = 1 }];
        if (!LineCatalog.HasLiveTimes(first.LineId))
        {
            // The app never gives new times for these lines, so the demo shouldn't either.
            return
            [
                NotificationText.ForReminder(demo, new LeaveTime(leaveAt), [], canGiveTime: true, coverage, now),
                NotificationText.ForProblems(demo, problems, hasStarted: false, isOnlyLate: false),
            ];
        }

        LeaveTime After(int minutes, LateReport? late = null) =>
            new(leaveAt.AddMinutes(minutes), arriveAt.AddMinutes(minutes), dueAt.AddMinutes(minutes), late);
        return
        [
            NotificationText.ForReminder(demo, After(0), [], canGiveTime: true, coverage, now),
            NotificationText.ForMove(demo, After(4), leaveAt, problems, coverage, now),
            NotificationText.ForWait(demo, After(16, new LateReport(LateReason.Gap)), TimeSpan.FromMinutes(11), problems, coverage),
        ];
    }

    private async Task SendAsync(List<NotificationText> texts, PushDevice device, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var text in texts)
            {
                await Task.Delay(_pause, cancellationToken);
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ExpoPushClient>().SendAsync(
                    new PushMessage(device.PushToken, text.Title, text.Body, text.Subtitle, Ttl: 60), cancellationToken);
            }
        }
        catch (Exception exception)
        {
            // Nobody waits for this task, so the demo just stops.
            logger.LogWarning("A demo stopped early: {Error}", exception.GetType().Name);
        }
        finally
        {
            _running.TryRemove(device.DeviceHash, out _);
        }
    }
}
