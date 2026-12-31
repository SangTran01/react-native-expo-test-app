using System.Net;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Reports;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Api.Notifications;

/// <summary>Tells people about problems on their commute, from shortly before they leave. Runs after each read of the feed.</summary>
public sealed class CommuteNotifier(
    AppDbContext db, ExpoPushClient expo, LeaveTimeEstimator estimator, ProblemFinder problemFinder, PollStatus pollStatus,
    TimeProvider clock, ILogger<CommuteNotifier> logger)
{
    // In 2,700 recorded TTC problems, 39% of delays were over within 3 minutes.
    private static readonly TimeSpan MinProblemAge = TimeSpan.FromMinutes(2);

    // If the server was down when a reminder was due, it is still worth sending for this long.
    private static readonly TimeSpan MaxReminderDelay = TimeSpan.FromMinutes(10);

    // Predictions change all the time. Replaying 40 minutes of them for the 510, these limits led to the
    // shortest waits, with an update on half of the trips. Reacting sooner sent twice as many and was no better.
    private static readonly TimeSpan MinMove = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MinMoveAge = TimeSpan.FromSeconds(45);

    // Expo asks for 15 minutes before looking for a receipt, and keeps receipts for a day.
    private static readonly TimeSpan ReceiptDelay = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ReceiptLifetime = TimeSpan.FromDays(1);

    /// <summary>Sends what is due. Anything that fails is tried again on the next run.</summary>
    /// <param name="currentAgencies">
    /// The agencies whose alerts could be read just now, or null for all of them. Problems on other lines aren't mentioned.
    /// </param>
    public async Task RunAsync(IReadOnlyCollection<string>? currentAgencies = null, CancellationToken cancellationToken = default)
    {
        string[] known = pollStatus.Go is null ? [Agencies.Ttc] : [Agencies.Ttc, Agencies.Go];
        await SendDueAsync(new Coverage(known, currentAgencies ?? known), cancellationToken);
        await CheckReceiptsAsync(cancellationToken);
    }

    private async Task SendDueAsync(Coverage coverage, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var localNow = clock.GetTorontoNow();
        var watched = await db.Commutes.AsNoTracking()
            .Where(commute => commute.Enabled)
            .Join(db.PushDevices, commute => commute.DeviceHash, device => device.DeviceHash,
                (commute, device) => new { Commute = commute, Device = device })
            .ToListAsync(cancellationToken);
        var due = watched
            .Select(item => (item.Commute, item.Device, Date: item.Commute.GetTravelDate(localNow, untilArrival: true)))
            .Where(item => item.Date is not null)
            .ToList();
        if (due.Count == 0)
        {
            return;
        }

        var openedBefore = now - MinProblemAge;
        var alerts = await db.Alerts.AsNoTracking()
            .Where(alert => coverage.Current.Contains(alert.Agency) && alert.ClearedAt == null && alert.FirstSeenAt <= openedBefore)
            .OrderBy(alert => alert.FirstSeenAt)
            .ToListAsync(cancellationToken);

        foreach (var (commute, device, travelDate) in due)
        {
            var date = travelDate!.Value;
            var found = await problemFinder.FindAsync(
                commute, commute.GetLinesAhead(date, localNow), alerts, date, now, cancellationToken);
            var problems = found.Select(ToNotified).ToList();
            // Leaving at another time is a new trip, so what was sent about the old one doesn't count.
            var sent = await db.SentNotifications.AsNoTracking()
                .Where(notification => notification.CommuteId == commute.Id
                    && notification.TravelDate == date
                    && (notification.LeaveFrom == null || notification.LeaveFrom == commute.LeaveFrom))
                .ToListAsync(cancellationToken);

            // With a problem that live times don't allow for, no time to leave can be relied on.
            var canGiveTime = found.All(problem => problem.IsAllowedFor(isLive: true));
            var last = sent.Where(notification => notification.LeaveAt is not null).MaxBy(notification => notification.SentAt);
            var toldLeaveAt = last?.LeaveAt is { } leaveAt ? TorontoTime.FromUtc(leaveAt) : date.ToDateTime(commute.LeaveFrom);
            var hasLeft = localNow >= toldLeaveAt;
            if (!sent.Any(notification => notification.IsReminder)
                && await FindDueReminderAsync(commute, date, localNow, cancellationToken) is { } leave)
            {
                canGiveTime = found.All(problem => problem.IsAllowedFor(leave.IsLive));
                var text = NotificationText.ForReminder(commute, leave, problems, canGiveTime, coverage, localNow);
                await SendAsync(
                    commute, device, date, problems, text, isReminder: true, canGiveTime ? leave.LeaveAt : null, localNow, cancellationToken);
            }
            else if (HasNews(problems, sent))
            {
                var newTime = canGiveTime && !hasLeft ? await estimator.EstimateAsync(commute, date, localNow, cancellationToken) : null;
                newTime = newTime?.IsLive == true ? newTime : null;
                var text = newTime is null
                    ? NotificationText.ForProblems(commute, problems, hasLeft, found.All(problem => problem.Allowance == Allowance.Always))
                    : NotificationText.ForReminder(commute, newTime, problems, canGiveTime, coverage, localNow);
                await SendAsync(commute, device, date, problems, text, isReminder: false, newTime?.LeaveAt, localNow, cancellationToken);
            }
            else if (canGiveTime && last is not null && !hasLeft
                && await FindMovedTimeAsync(commute, date, last, toldLeaveAt, localNow, cancellationToken) is { } moved)
            {
                var text = NotificationText.ForMove(commute, moved, toldLeaveAt, problems, coverage, localNow);
                await SendAsync(commute, device, date, problems, text, isReminder: true, moved.LeaveAt, localNow, cancellationToken);
            }
        }
    }

    /// <summary>Returns the new time to leave if the one people were told last has been wrong for a while.</summary>
    private async Task<LeaveTime?> FindMovedTimeAsync(
        Commute commute, DateOnly date, SentNotification last, DateTime toldLeaveAt, DateTime localNow, CancellationToken cancellationToken)
    {
        var leave = await estimator.EstimateAsync(commute, date, localNow, cancellationToken);
        var hasMoved = leave.IsLive && (leave.LeaveAt - toldLeaveAt).Duration() >= MinMove;
        var now = clock.GetUtcNow().UtcDateTime;
        if (hasMoved && now - last.MovedSince >= MinMoveAge)
        {
            return leave;
        }

        if (hasMoved != last.MovedSince is not null)
        {
            DateTime? movedSince = hasMoved ? now : null;
            await db.SentNotifications
                .Where(notification => notification.Id == last.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(notification => notification.MovedSince, movedSince), cancellationToken);
        }

        return null;
    }

    private async Task<LeaveTime?> FindDueReminderAsync(
        Commute commute, DateOnly date, DateTime localNow, CancellationToken cancellationToken)
    {
        // On the way, the next streetcar is no longer theirs to catch.
        if (commute.RemindMinutes is not { } minutes || commute.GetTravelDate(localNow) != date)
        {
            return null;
        }

        var leave = await estimator.EstimateAsync(commute, date, localNow, cancellationToken);
        return localNow >= leave.LeaveAt.AddMinutes(-minutes) && localNow <= leave.LeaveAt + MaxReminderDelay ? leave : null;
    }

    private static NotifiedProblem ToNotified(LineProblem problem) => new()
    {
        AlertId = problem.Alert.Id,
        LineId = problem.Line.LineId,
        Summary = problem.Summary,
        Severity = problem.Severity,
    };

    /// <summary>Whether any problem is new for this trip, or worse than when it was last sent.</summary>
    private static bool HasNews(List<NotifiedProblem> problems, List<SentNotification> sent)
    {
        var known = sent.SelectMany(notification => notification.Problems).ToList();
        // The TTC sometimes removes an alert and posts it again under a new ID, so compare the wording too.
        return problems.Any(problem => !known.Any(earlier =>
            earlier.LineId == problem.LineId
            && (earlier.AlertId == problem.AlertId || earlier.Summary == problem.Summary)
            && earlier.Severity >= problem.Severity));
    }

    private async Task SendAsync(
        Commute commute, PushDevice device, DateOnly date, List<NotifiedProblem> problems, NotificationText text,
        bool isReminder, DateTime? leaveAt, DateTime localNow, CancellationToken cancellationToken)
    {
        var sentAt = clock.GetUtcNow().UtcDateTime;
        // Advice about leaving is no use later, but a problem still is.
        var isAboutLeaving = isReminder || leaveAt is not null || localNow < date.ToDateTime(commute.LeaveFrom);
        var usefulUntil = isAboutLeaving ? commute.LeaveUntil : commute.EndsAt;
        var secondsLeft = (int)(date.ToDateTime(usefulUntil) - localNow).TotalSeconds;
        var message = new PushMessage(
            device.PushToken,
            text.Title,
            text.Body,
            text.Subtitle,
            Ttl: Math.Max(secondsLeft, 60),
            CollapseId: $"{commute.Id:N}-{date:yyyyMMdd}",
            // Lets the app open this notification in its history.
            Data: new { sentAt, hasProblems = problems.Count > 0 });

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
            LeaveFrom = commute.LeaveFrom,
            SentAt = sentAt,
            IsReminder = isReminder,
            LeaveAt = leaveAt is { } time ? TorontoTime.ToUtc(time) : null,
            Title = text.Title,
            Body = text.Body,
            Problems = problems,
            TicketId = ticket.Id,
        });
        // Saved one at a time, so that a later failure can't cause this one to be sent twice.
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Sent a {Kind} about {Count} problems", isReminder ? "reminder" : "warning", problems.Count);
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
