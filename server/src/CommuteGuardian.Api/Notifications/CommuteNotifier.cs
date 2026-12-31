using System.Net;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Reports;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Api.Notifications;

/// <summary>Tells people about problems on their commute, from shortly before they leave. Runs after each read of the feed.</summary>
public sealed class CommuteNotifier(
    AppDbContext db, ExpoPushClient expo, LeaveTimeEstimator estimator, ProblemFinder problemFinder, WaitTracker waitTracker,
    PollStatus pollStatus, TimeProvider clock, ILogger<CommuteNotifier> logger)
{
    // In 2,700 recorded TTC problems, 39% of delays were over within 3 minutes.
    private static readonly TimeSpan MinProblemAge = TimeSpan.FromMinutes(2);

    // If the server was down when a reminder was due, it is still worth sending for this long.
    private static readonly TimeSpan MaxReminderDelay = TimeSpan.FromMinutes(10);

    // Predictions change all the time. Replaying 40 minutes of them for the 510, these limits led to the
    // shortest waits, with an update on half of the trips. Reacting sooner sent twice as many and was no better.
    private static readonly TimeSpan MinMove = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MinMoveAge = TimeSpan.FromSeconds(45);

    // At the stop, there is nothing to do about a shorter delay.
    private static readonly TimeSpan MinWaitChange = TimeSpan.FromMinutes(5);

    // Long enough to have left a little late, and to have said so.
    private static readonly TimeSpan MissedAfter = TimeSpan.FromMinutes(5);

    // A time to leave given longer before than this needs another reminder. That is more than people can choose.
    private static readonly TimeSpan FarAhead = TimeSpan.FromMinutes(30);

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
            var canGiveTime = found.All(problem => problem.IsAllowedFor(isCurrent: true));
            var last = sent.Where(notification => notification.LeaveAt is not null).MaxBy(notification => notification.SentAt);
            var toldLeaveAt = last?.LeaveAt is { } leaveAt ? TorontoTime.FromUtc(leaveAt) : date.ToDateTime(commute.LeaveFrom);
            // Few people will say that they left, so after that time they get only one more.
            var hasLeft = commute.HasLeft(date);
            var isPast = localNow >= toldLeaveAt;
            if (hasLeft)
            {
                await FollowAsync(commute.Id, device, date, found, HasNews(problems, sent), coverage, localNow, cancellationToken);
                continue;
            }

            var isReminded = sent.Any(notification => notification.IsReminder);
            var isFarAhead = last is not null && toldLeaveAt - TorontoTime.FromUtc(last.SentAt) > FarAhead;
            if ((!isReminded || isFarAhead)
                && await FindDueReminderAsync(commute, date, isFirst: !isReminded, localNow, cancellationToken) is { } leave)
            {
                canGiveTime = found.All(problem => problem.IsAllowedFor(leave.IsCurrent));
                var text = NotificationText.ForReminder(commute, leave, problems, canGiveTime, coverage, localNow);
                await SendAsync(
                    commute, device, date, problems, text, isReminder: true, canGiveTime ? leave : null, localNow, cancellationToken);
            }
            else if (HasNews(problems, sent))
            {
                var newTime = canGiveTime && !isPast ? await estimator.EstimateAsync(commute, date, localNow, cancellationToken) : null;
                newTime = newTime?.IsCurrent == true ? newTime : null;
                var text = newTime is null
                    ? NotificationText.ForProblems(commute, problems, isPast, found.All(problem => problem.MinutesLate is not null))
                    : NotificationText.ForReminder(commute, newTime, problems, canGiveTime, coverage, localNow);
                await SendAsync(commute, device, date, problems, text, isReminder: false, newTime, localNow, cancellationToken);
            }
            else if (canGiveTime && last is not null && !isPast
                && await FindMovedTimeAsync(commute, date, last, toldLeaveAt, localNow, cancellationToken) is { } moved)
            {
                var text = (moved.LeaveAt - toldLeaveAt).Duration() >= MinMove
                    ? NotificationText.ForMove(commute, moved, toldLeaveAt, problems, coverage, localNow)
                    : NotificationText.ForArrival(commute, moved, problems);
                await SendAsync(commute, device, date, problems, text, isReminder: true, moved, localNow, cancellationToken);
            }
            else if (canGiveTime && last is not null && localNow >= toldLeaveAt + MissedAfter && !HasMissedOne(sent)
                && await FindNextTimeAsync(commute, date, localNow, cancellationToken) is { } next)
            {
                var text = NotificationText.ForMissed(commute, next, localNow);
                await SendAsync(commute, device, date, problems, text, isReminder: true, next, localNow, cancellationToken);
            }
        }
    }

    /// <summary>Tells people who left about new problems, and about changes to what they are waiting for.</summary>
    private async Task FollowAsync(
        Guid commuteId, PushDevice device, DateOnly date, List<LineProblem> found, bool hasNews, Coverage coverage,
        DateTime localNow, CancellationToken cancellationToken)
    {
        var commute = await db.Commutes.SingleOrDefaultAsync(item => item.Id == commuteId, cancellationToken);
        if (commute?.Departure is not { } departure || !commute.HasLeft(date))
        {
            // They took it back, or deleted the commute, just now.
            return;
        }

        var problems = found.Select(ToNotified).ToList();
        var wait = await waitTracker.UpdateAsync(commute, date, localNow, cancellationToken);
        if (wait is not null && !found.All(problem => problem.IsAllowedFor(isCurrent: true)))
        {
            // With a problem further on, nobody knows when they arrive.
            wait = wait with { ArriveAt = null, Late = null };
        }

        var toldArriveAt = departure.ToldArriveAt is { } told ? TorontoTime.FromUtc(told) : (DateTime?)null;
        var change = wait?.ArriveAt is null
            ? TimeSpan.Zero
            : GetLateness(commute, date, wait.ArriveAt) - GetLateness(commute, date, toldArriveAt);
        // GO's late trains are problems already.
        var isDelayed = LineCatalog.GetFeedRoute(commute.Lines[0].LineId)?.Agency != Agencies.Go
            && departure.DueAt - departure.ToldDueAt >= MinWaitChange;
        var isWrong = wait is not null && (isDelayed || change.Duration() >= NotificationText.MinArrivalChange);
        var now = clock.GetUtcNow().UtcDateTime;
        var isWrongForLong = isWrong && now - departure.WrongSince >= MinMoveAge;
        departure.WrongSince = isWrong ? departure.WrongSince ?? now : null;
        await db.SaveChangesAsync(cancellationToken);
        if (!hasNews && !isWrongForLong)
        {
            return;
        }

        var text = hasNews
            ? NotificationText.ForProblems(commute, problems, hasStarted: true, found.All(problem => problem.MinutesLate is not null), wait)
            : NotificationText.ForWait(commute, wait!, change, problems, coverage);
        var isSent = await SendAsync(
            commute, device, date, problems, text, isReminder: false, leave: null, localNow, cancellationToken);
        if (isSent && wait is not null)
        {
            departure.ToldDueAt = departure.DueAt;
            departure.ToldArriveAt = wait.ArriveAt is { } arriveAt ? TorontoTime.ToUtc(arriveAt) : departure.ToldArriveAt;
            departure.WrongSince = null;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Whether people were given another time to leave after an earlier one had passed.</summary>
    private static bool HasMissedOne(List<SentNotification> sent)
    {
        var told = sent.Where(notification => notification.LeaveAt is not null).OrderBy(notification => notification.Id).ToList();
        // Only the time given just before counts, because it replaced the ones before that.
        return told.Zip(told.Skip(1)).Any(pair => pair.First.LeaveAt <= pair.Second.SentAt);
    }

    /// <summary>Returns the next time to leave if missing the last one makes people a lot later.</summary>
    private async Task<LeaveTime?> FindNextTimeAsync(
        Commute commute, DateOnly date, DateTime localNow, CancellationToken cancellationToken)
    {
        var leave = await estimator.EstimateAsync(commute, date, localNow, cancellationToken);
        return leave.LeaveAt >= localNow.AddMinutes(-1) && GetLateness(commute, date, leave.ArriveAt) >= NotificationText.MinArrivalChange ? leave : null;
    }

    private static TimeSpan GetLateness(Commute commute, DateOnly date, DateTime? arriveAt) =>
        arriveAt is { } time && commute.Arrival is { } plan && time > date.ToDateTime(plan.ArriveBy)
            ? time - date.ToDateTime(plan.ArriveBy)
            : TimeSpan.Zero;

    /// <summary>Returns the new times if those people were told last have been wrong for a while.</summary>
    private async Task<LeaveTime?> FindMovedTimeAsync(
        Commute commute, DateOnly date, SentNotification last, DateTime toldLeaveAt, DateTime localNow, CancellationToken cancellationToken)
    {
        var leave = await estimator.EstimateAsync(commute, date, localNow, cancellationToken);
        var toldLateness = GetLateness(commute, date, last.ArriveAt is { } told ? TorontoTime.FromUtc(told) : null);
        var hasMoved = leave.IsCurrent
            && ((leave.LeaveAt - toldLeaveAt).Duration() >= MinMove
                || (leave.ArriveAt is not null && (GetLateness(commute, date, leave.ArriveAt) - toldLateness).Duration() >= NotificationText.MinArrivalChange));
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

    /// <param name="isFirst">Whether there was no reminder yet for this trip.</param>
    private async Task<LeaveTime?> FindDueReminderAsync(
        Commute commute, DateOnly date, bool isFirst, DateTime localNow, CancellationToken cancellationToken)
    {
        // On the way, the next streetcar is no longer theirs to catch.
        if (commute.RemindMinutes is not { } minutes || (isFirst && commute.GetTravelDate(localNow) != date))
        {
            return null;
        }

        var leave = await estimator.EstimateAsync(commute, date, localNow, cancellationToken);
        // If they have to leave much later, say so before they leave at the usual time.
        var isForLaterTrain = isFirst && leave.IsCurrent && leave.BoardAt is null;
        var remindAbout = isForLaterTrain ? date.ToDateTime(commute.LeaveFrom) : leave.LeaveAt;
        return localNow >= remindAbout.AddMinutes(-minutes) && localNow <= leave.LeaveAt + MaxReminderDelay ? leave : null;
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

    /// <returns>Whether Expo accepted it.</returns>
    private async Task<bool> SendAsync(
        Commute commute, PushDevice device, DateOnly date, List<NotifiedProblem> problems, NotificationText text,
        bool isReminder, LeaveTime? leave, DateTime localNow, CancellationToken cancellationToken)
    {
        var sentAt = clock.GetUtcNow().UtcDateTime;
        // Advice about leaving is no use later, but a problem still is.
        var isAboutLeaving = isReminder || leave is not null || localNow < date.ToDateTime(commute.LeaveFrom);
        var usefulUntil = date.ToDateTime(isAboutLeaving ? commute.LeaveUntil : commute.GetEndsAt(date));
        if (leave is not null && leave.LeaveAt + MissedAfter > usefulUntil)
        {
            usefulUntil = leave.LeaveAt + MissedAfter;
        }

        var secondsLeft = (int)(usefulUntil - localNow).TotalSeconds;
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
            return false;
        }

        if (!ticket.IsOk)
        {
            await HandleErrorAsync(ticket, device.DeviceHash, registeredBefore: null, cancellationToken);
            return false;
        }

        db.SentNotifications.Add(new SentNotification
        {
            CommuteId = commute.Id,
            TravelDate = date,
            LeaveFrom = commute.LeaveFrom,
            SentAt = sentAt,
            IsReminder = isReminder,
            LeaveAt = leave is null ? null : TorontoTime.ToUtc(leave.LeaveAt),
            ArriveAt = leave?.ArriveAt is { } arriveAt ? TorontoTime.ToUtc(arriveAt) : null,
            Title = text.Title,
            Body = text.Body,
            Problems = problems,
            TicketId = ticket.Id,
        });
        // Saved one at a time, so that a later failure can't cause this one to be sent twice.
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Sent a {Kind} about {Count} problems", isReminder ? "reminder" : "warning", problems.Count);
        return true;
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
