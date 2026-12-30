using System.Globalization;
using System.Net;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Reports;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Api.Notifications;

/// <summary>Tells people about problems on their commute shortly before they leave. Runs after each read of the feed.</summary>
public sealed class CommuteNotifier(
    AppDbContext db, ExpoPushClient expo, TimeProvider clock, ILogger<CommuteNotifier> logger)
{
    // In 2,700 recorded TTC problems, most were over within 30 minutes and 39% of delays within 3.
    // Warning earlier or sooner than this mostly adds alerts that no longer matter on departure.
    private static readonly TimeSpan WarnBefore = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan MinProblemAge = TimeSpan.FromMinutes(2);

    // Expo asks for 15 minutes before looking for a receipt, and keeps receipts for a day.
    private static readonly TimeSpan ReceiptDelay = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ReceiptLifetime = TimeSpan.FromDays(1);

    private const int MaxBodyLength = 600;

    /// <summary>Sends what is due. Anything that fails is tried again on the next run.</summary>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        await SendDueAsync(cancellationToken);
        await CheckReceiptsAsync(cancellationToken);
    }

    private async Task SendDueAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var localNow = clock.GetTorontoNow();
        var watched = await db.Commutes.AsNoTracking()
            .Where(commute => commute.Enabled)
            .Join(db.PushDevices, commute => commute.DeviceHash, device => device.DeviceHash,
                (commute, device) => new { Commute = commute, Device = device })
            .ToListAsync(cancellationToken);
        var due = watched
            .Select(item => (item.Commute, item.Device, Date: GetTravelDate(item.Commute, localNow)))
            .Where(item => item.Date is not null)
            .ToList();
        if (due.Count == 0)
        {
            return;
        }

        var openedBefore = now - MinProblemAge;
        var alerts = await db.Alerts.AsNoTracking()
            .Where(alert => alert.ClearedAt == null && alert.FirstSeenAt <= openedBefore)
            .OrderBy(alert => alert.FirstSeenAt)
            .ToListAsync(cancellationToken);

        foreach (var (commute, device, date) in due)
        {
            var problems = FindProblems(commute, alerts, now);
            if (problems.Count > 0 && await HasNewsAsync(commute.Id, date!.Value, problems, cancellationToken))
            {
                await SendAsync(commute, device, date.Value, problems, localNow, cancellationToken);
            }
        }
    }

    /// <summary>Returns the day of the trip that is under way or about to start, or null if there is none.</summary>
    private static DateOnly? GetTravelDate(Commute commute, DateTime localNow)
    {
        // A trip just after midnight is warned about on the day before.
        var today = DateOnly.FromDateTime(localNow);
        foreach (var date in new[] { today, today.AddDays(1) })
        {
            var weekday = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
            if (commute.Days.Contains(weekday)
                && localNow >= date.ToDateTime(commute.LeaveFrom) - WarnBefore
                && localNow <= date.ToDateTime(commute.LeaveUntil))
            {
                return date;
            }
        }

        return null;
    }

    private static List<NotifiedProblem> FindProblems(Commute commute, List<AlertRecord> alerts, DateTime now) => (
        from line in commute.Lines
        let routeId = LineCatalog.GetTtcRouteId(line.LineId)
        where routeId is not null
        from alert in alerts
        where AlertRules.Affects(alert, routeId, line, now)
        select new NotifiedProblem
        {
            AlertId = alert.Id,
            LineId = line.LineId,
            Summary = AlertRules.Summarize(alert.Header),
            Severity = AlertRules.GetSeverity(alert),
        })
        .DistinctBy(problem => (problem.LineId, problem.Summary))
        .ToList();

    /// <summary>Whether any problem is new for this trip, or worse than when it was last sent.</summary>
    private async Task<bool> HasNewsAsync(
        Guid commuteId, DateOnly date, List<NotifiedProblem> problems, CancellationToken cancellationToken)
    {
        var sent = (await db.SentNotifications.AsNoTracking()
            .Where(notification => notification.CommuteId == commuteId && notification.TravelDate == date)
            .ToListAsync(cancellationToken))
            .SelectMany(notification => notification.Problems)
            .ToList();
        // The TTC sometimes removes an alert and posts it again under a new ID, so compare the wording too.
        return problems.Any(problem => !sent.Any(earlier =>
            earlier.LineId == problem.LineId
            && (earlier.AlertId == problem.AlertId || earlier.Summary == problem.Summary)
            && earlier.Severity >= problem.Severity));
    }

    private async Task SendAsync(
        Commute commute, PushDevice device, DateOnly date, List<NotifiedProblem> problems, DateTime localNow,
        CancellationToken cancellationToken)
    {
        var hasStarted = localNow >= date.ToDateTime(commute.LeaveFrom);
        var title = hasStarted ? "⚠️ Problem on your route" : "⚠️ Consider leaving early";
        var body = string.Join('\n', problems.Select(problem =>
            $"{LineCatalog.GetName(commute.Lines.First(line => line.LineId == problem.LineId))}: {problem.Summary}"));
        if (body.Length > MaxBodyLength)
        {
            body = body[..(MaxBodyLength - 1)] + "…";
        }

        var secondsLeft = (int)(date.ToDateTime(commute.LeaveUntil) - localNow).TotalSeconds;
        var message = new PushMessage(
            device.PushToken,
            title,
            body,
            Subtitle: $"{commute.Name} · {FormatWindow(commute.LeaveFrom, commute.LeaveUntil)}",
            Ttl: Math.Max(secondsLeft, 60),
            CollapseId: $"{commute.Id:N}-{date:yyyyMMdd}",
            Data: new { commuteId = commute.Id });

        PushResult ticket;
        try
        {
            ticket = await expo.SendAsync(message, cancellationToken);
        }
        catch (HttpRequestException exception) when (
            exception.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
            and not HttpStatusCode.TooManyRequests)
        {
            // Expo rejected this one message, so carry on with the others.
            logger.LogError("Expo rejected a notification with status {Status}", (int)exception.StatusCode);
            return;
        }

        if (!ticket.IsOk)
        {
            await HandleErrorAsync(ticket, device.DeviceHash, registeredBefore: null, cancellationToken);
            return;
        }

        db.SentNotifications.Add(new SentNotification
        {
            CommuteId = commute.Id,
            TravelDate = date,
            SentAt = clock.GetUtcNow().UtcDateTime,
            Title = title,
            Body = body,
            Problems = problems,
            TicketId = ticket.Id,
        });
        // Saved one at a time, so that a later failure can't cause this one to be sent twice.
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Sent a notification about {Count} problems", problems.Count);
    }

    /// <summary>Formats times as the app does, such as "7:45–8:15 AM".</summary>
    private static string FormatWindow(TimeOnly from, TimeOnly until)
    {
        var start = from.ToString(from.Hour < 12 == until.Hour < 12 ? "h:mm" : "h:mm tt", CultureInfo.InvariantCulture);
        return $"{start}–{until.ToString("h:mm tt", CultureInfo.InvariantCulture)}";
    }

    private async Task CheckReceiptsAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var sentBefore = now - ReceiptDelay;
        var waiting = await db.SentNotifications
            .Where(notification => notification.TicketId != null
                && notification.ReceiptCheckedAt == null
                && notification.SentAt <= sentBefore)
            .OrderBy(notification => notification.Id)
            .Take(ExpoPushClient.MaxReceipts)
            .ToListAsync(cancellationToken);
        if (waiting.Count == 0)
        {
            return;
        }

        var receipts = await expo.GetReceiptsAsync([.. waiting.Select(notification => notification.TicketId!)], cancellationToken);
        foreach (var notification in waiting)
        {
            if (receipts.TryGetValue(notification.TicketId!, out var receipt))
            {
                notification.ReceiptCheckedAt = now;
                if (!receipt.IsOk)
                {
                    var deviceHash = await db.Commutes
                        .Where(commute => commute.Id == notification.CommuteId)
                        .Select(commute => commute.DeviceHash)
                        .SingleAsync(cancellationToken);
                    await HandleErrorAsync(receipt, deviceHash, notification.SentAt, cancellationToken);
                }
            }
            else if (notification.SentAt < now - ReceiptLifetime)
            {
                notification.ReceiptCheckedAt = now;
                logger.LogWarning("Expo never confirmed what happened to notification {Id}", notification.Id);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <param name="registeredBefore">Keeps a device that has registered again since this time.</param>
    private async Task HandleErrorAsync(
        PushResult result, string deviceHash, DateTime? registeredBefore, CancellationToken cancellationToken)
    {
        // Expo's message is left out because it can contain the device's push token.
        logger.LogWarning("A notification was not delivered: {Error}", result.Details?.Error ?? "unknown error");
        if (result.IsUnregistered)
        {
            await db.PushDevices
                .Where(device => device.DeviceHash == deviceHash
                    && (registeredBefore == null || device.UpdatedAt <= registeredBefore))
                .ExecuteDeleteAsync(cancellationToken);
        }
    }
}
