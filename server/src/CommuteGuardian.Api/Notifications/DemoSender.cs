using System.Text.Json.Serialization;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Reports;

namespace CommuteGuardian.Api.Notifications;

/// <summary>A made-up trip, for the app to show while its notifications arrive.</summary>
/// <param name="EndsAfterSeconds">When the app should go back to what is really happening.</param>
/// <param name="SendsNotifications">Whether they are on for this device. Without them, there is only something to see in the app.</param>
public sealed record DemoResponse(CommuteResponse Commute, int EndsAfterSeconds, bool SendsNotifications, List<DemoStep> Steps);

/// <param name="AfterSeconds">Counted from the start of the demo.</param>
/// <param name="Caption">What is going on, for people who watch.</param>
/// <param name="Notification">Null if people wouldn't get one at this point.</param>
public sealed record DemoStep(
    int AfterSeconds, string Caption, CommuteReport Report, [property: JsonIgnore] NotificationText? Notification);

/// <summary>Plays a bad day that ends well, with made-up times, to show how the app works.</summary>
public sealed class DemoSender(
    IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock, ILogger<DemoSender> logger)
{
    private const int EndsAfterSeconds = 180;

    private static readonly string[] SubwayCauses = ["track work", "a cleanup", "a signal problem", "a medical emergency"];
    private static readonly string[] TrainCauses = ["track work", "a cleanup", "a signal problem", "rail traffic"];
    private static readonly string[] StreetcarCauses = ["track work", "a cleanup", "traffic", "a collision"];
    private static readonly string[] BusCauses = ["road work", "a cleanup", "traffic", "a collision"];

    // Shorter in tests.
    private readonly TimeSpan _second = configuration.GetValue("Demo:Second", TimeSpan.FromSeconds(1));

    private readonly Dictionary<string, CancellationTokenSource> _running = [];

    /// <summary>Starts sending in the background, in place of any demo that this device is still getting.</summary>
    /// <param name="device">Null if notifications are off.</param>
    public DemoResponse Start(Commute commute, PushDevice? device)
    {
        var causes = GetCauses(commute.Lines[0].LineId);
        var demo = Create(commute, causes[Random.Shared.Next(causes.Length)], clock.GetTorontoNow(), sendsNotifications: device is not null);
        Stop(commute.DeviceHash);
        if (device is not null)
        {
            var stopping = new CancellationTokenSource();
            lock (_running)
            {
                _running[device.DeviceHash] = stopping;
            }

            _ = SendAsync(demo.Steps, device, stopping);
        }

        return demo;
    }

    public void Stop(string deviceHash)
    {
        CancellationTokenSource? running;
        lock (_running)
        {
            _running.Remove(deviceHash, out running);
        }

        running?.Cancel();
    }

    /// <summary>Lists what could go wrong on a line.</summary>
    public static string[] GetCauses(string lineId) =>
        LineCatalog.Find(lineId) is not { } line ? BusCauses
        : LineCatalog.GetFeedRoute(lineId)?.Agency == Agencies.Go ? TrainCauses
        : LineCatalog.HasLiveTimes(line.Id) ? StreetcarCauses
        : SubwayCauses;

    /// <summary>
    /// Tells a story about this commute: a reminder, a delay before leaving, a longer one at the stop, and then its end.
    /// </summary>
    public static DemoResponse Create(Commute commute, string cause, DateTime localNow, bool sendsNotifications)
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
            Id = commute.Id,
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
        var summary = $"Delays due to {cause}.";
        List<NotifiedProblem> problems = [new() { AlertId = 0, LineId = first.LineId, Summary = summary, Severity = 1 }];

        CommuteReport Report(bool hasProblem, LeaveTime time, bool hasLeft = false) => new(
            TorontoTime.ToUtc(localNow),
            [.. commute.Lines.Select((line, index) => new LineReport(
                line.LineId,
                LineCatalog.GetName(line),
                line.Direction,
                hasProblem && index == 0 ? LineStatus.Problem : LineStatus.Ok,
                hasProblem && index == 0 ? [summary] : []))],
            hasLeft ? null : CommuteReporter.ToReport(time) with { AllowsForProblems = hasProblem && time.IsCurrent },
            time.BoardAt is { } boardAt ? CreateArrivals(first, dueAt, boardAt) : null,
            hasLeft ? CommuteReporter.ToProgress(time) : null);

        if (!LineCatalog.HasLiveTimes(first.LineId))
        {
            // The app never gives new times for these lines, so the demo shouldn't either.
            var usual = new LeaveTime(leaveAt);
            return new DemoResponse(CommuteResponse.From(demo), EndsAfterSeconds, sendsNotifications,
            [
                new(10, "It’s almost time to leave, and everything is running normally.", Report(false, usual),
                    NotificationText.ForReminder(demo, usual, [], canGiveTime: true, coverage, now)),
                new(30, "Now there’s a delay. This line has no live times, so the app suggests leaving early.", Report(true, usual),
                    NotificationText.ForProblems(demo, problems, hasStarted: false, isOnlyLate: false)),
                new(150, "The delay is over.", Report(false, usual), Notification: null),
            ]);
        }

        LeaveTime After(int minutes, LateReport? late = null) =>
            new(leaveAt.AddMinutes(minutes), arriveAt.AddMinutes(minutes), dueAt.AddMinutes(minutes), late);
        var longer = After(16, new LateReport(LateReason.Gap));
        var over = After(5);
        return new DemoResponse(CommuteResponse.From(demo), EndsAfterSeconds, sendsNotifications,
        [
            new(10, "It’s almost time to leave, and everything is running normally.", Report(false, After(0)),
                NotificationText.ForReminder(demo, After(0), [], canGiveTime: true, coverage, now)),
            new(30, "Now there’s a delay, so you can leave later.", Report(true, After(4)),
                NotificationText.ForMove(demo, After(4), leaveAt, problems, coverage, now)),
            new(60, "Skipping ahead: you’ve left, and the delay got longer.", Report(true, longer, hasLeft: true),
                NotificationText.ForWait(demo, longer, longer.ArriveAt!.Value - arriveAt.AddMinutes(5), problems, coverage)),
            new(150, "The delay is over, and you’re back on time.", Report(false, over, hasLeft: true),
                NotificationText.ForWait(demo, over, over.ArriveAt!.Value - longer.ArriveAt.Value, [], coverage)),
        ]);
    }

    /// <param name="dueAt">When the first one should have come.</param>
    /// <param name="boardAt">When it comes now.</param>
    private static ArrivalsReport CreateArrivals(CommuteLine first, DateTime dueAt, DateTime boardAt)
    {
        var isGo = LineCatalog.GetFeedRoute(first.LineId)?.Agency == Agencies.Go;
        int[] gaps = isGo ? [0, 30, 60] : [0, 7, 15];
        var times = gaps.Select(minutes => TorontoTime.ToUtc(boardAt.AddMinutes(minutes))).ToList();
        // Later trains are too far off to be late already.
        return isGo
            ? new ArrivalsReport(IsTooEarly: false, times[..1],
                [.. gaps.Select(minutes => new TrainReport(TorontoTime.ToUtc(dueAt.AddMinutes(minutes)), minutes == 0 ? times[0] : null, IsCancelled: false))])
            : new ArrivalsReport(IsTooEarly: false, times);
    }

    private async Task SendAsync(List<DemoStep> steps, PushDevice device, CancellationTokenSource stopping)
    {
        try
        {
            var sentAfter = 0;
            foreach (var step in steps)
            {
                await Task.Delay(_second * (step.AfterSeconds - sentAfter), stopping.Token);
                sentAfter = step.AfterSeconds;
                if (step.Notification is not { } text)
                {
                    continue;
                }

                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ExpoPushClient>().SendAsync(
                    new PushMessage(device.PushToken, text.Title, text.Body, text.Subtitle, Ttl: 60), stopping.Token);
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // Someone stopped it, or started another.
        }
        catch (Exception exception)
        {
            // Nobody waits for this task, so the demo just stops.
            logger.LogWarning("A demo stopped early: {Error}", exception.GetType().Name);
        }
        finally
        {
            lock (_running)
            {
                if (_running.GetValueOrDefault(device.DeviceHash) == stopping)
                {
                    _running.Remove(device.DeviceHash);
                }
            }
        }
    }
}
