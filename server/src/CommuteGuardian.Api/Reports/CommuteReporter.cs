using System.Globalization;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Go;
using CommuteGuardian.Api.Trips;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Api.Reports;

public enum LineStatus
{
    Ok,
    Problem,

    /// <summary>There is no current data for this line, so it may or may not have a problem.</summary>
    Unavailable,
}

/// <param name="MinutesLate">Set if the only problem is a train that is a little late. 0 if it isn't known by how much.</param>
public sealed record LineReport(
    string Id, string Name, string? Direction, LineStatus Status, List<string> Problems, int? MinutesLate = null);

/// <summary>When to leave for the trip about to start. Times are Toronto local time, such as "07:45".</summary>
/// <param name="ArriveAt">When the trip should end, if that is known from live times or GO's timetable.</param>
/// <param name="BoardAt">When the first streetcar or bus is due, if live times are known.</param>
/// <param name="Late">Why the trip would end too late, or null if it wouldn't.</param>
/// <param name="AllowsForProblems">Whether there are problems, but only delays that the live times allow for.</param>
public sealed record LeaveReport(
    string LeaveAt, string? ArriveAt, string? BoardAt, LateReport? Late = null, bool AllowsForProblems = false);

/// <summary>When the next streetcars or buses should reach the stop where a commute starts.</summary>
/// <param name="IsTooEarly">Whether the trip is too far off for these to matter, so they weren't looked up.</param>
/// <param name="Times">In UTC, soonest first. Empty if the agency gives none.</param>
/// <param name="Trains">For GO, the same ones compared with the timetable, and cancelled ones too.</param>
public sealed record ArrivalsReport(bool IsTooEarly, List<DateTime> Times, List<TrainReport>? Trains = null);

/// <param name="ScheduledAt">When it leaves by the timetable, in UTC.</param>
/// <param name="ExpectedAt">When it should really leave, or null if GO isn't tracking it yet.</param>
public sealed record TrainReport(DateTime ScheduledAt, DateTime? ExpectedAt, bool IsCancelled);

/// <param name="CheckedAt">When alerts were last read successfully. If the lines are from two agencies, the older time.</param>
/// <param name="Leave">Set only for a trip planned to arrive on time, from 30 minutes before it usually starts until it should end.</param>
/// <param name="Arrivals">Null if the first line has no live times, or its stop isn't known.</param>
/// <param name="OnTheWay">Set only if people said that they left, and it is known how the trip is going.</param>
public sealed record CommuteReport(
    DateTime? CheckedAt, List<LineReport> Lines, LeaveReport? Leave, ArrivalsReport? Arrivals, OnTheWayReport? OnTheWay = null);

/// <summary>How a trip is going that people left for. Times are Toronto local time.</summary>
/// <param name="BoardAt">When the vehicle that they are waiting for is due, or null if they are most likely on it.</param>
/// <param name="ArriveAt">When the trip should end.</param>
/// <param name="Late">Why it would end too late, if they are still waiting.</param>
public sealed record OnTheWayReport(string? BoardAt, string? ArriveAt, LateReport? Late);

/// <summary>Reports the current state of every line on a commute.</summary>
public sealed class CommuteReporter(
    AppDbContext db, PollStatus pollStatus, LeaveTimeEstimator estimator, ProblemFinder problemFinder,
    DepartureFinder departures, GoTrains goTrains, WaitTracker waitTracker, TimeProvider clock)
{
    private const int MaxArrivals = 3;

    public async Task<CommuteReport> CreateAsync(Commute commute, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var alerts = await db.Alerts.AsNoTracking()
            .Where(alert => alert.ClearedAt == null)
            .OrderByDescending(alert => alert.FirstSeenAt)
            .ToListAsync(cancellationToken);

        // Older data isn't reported as "ok", because it could hide a problem.
        var statuses = commute.Lines
            .Select(line => (Line: line, Status: pollStatus.Find(LineCatalog.GetFeedRoute(line.LineId)?.Agency)))
            .ToList();
        var checkedLines = statuses.Where(item => item.Status?.IsCurrent(now) == true).Select(item => item.Line).ToList();
        var date = commute.GetTravelDate(clock.GetTorontoNow(), untilArrival: true);
        var problems = await problemFinder.FindAsync(commute, checkedLines, alerts, date, now, cancellationToken);
        var lines = commute.Lines.Select(line =>
        {
            var ofLine = problems.Where(problem => problem.Line == line).ToList();
            var summaries = ofLine.Select(problem => problem.Summary).ToList();
            return new LineReport(
                line.LineId,
                LineCatalog.GetName(line),
                line.Direction,
                !checkedLines.Contains(line) ? LineStatus.Unavailable : summaries.Count == 0 ? LineStatus.Ok : LineStatus.Problem,
                summaries,
                ofLine.Count > 0 && ofLine.All(problem => problem.IsMinor) ? ofLine.Max(problem => problem.MinutesLate) : null);
        }).ToList();

        var leave = await FindLeaveTimeAsync(commute, cancellationToken);
        if (leave is not null && problems.Count > 0)
        {
            leave = leave with { AllowsForProblems = problems.All(problem => problem.IsAllowedFor(isCurrent: leave.ArriveAt is not null || leave.BoardAt is not null)) };
        }

        return new CommuteReport(
            statuses.Min(item => item.Status?.LastSuccessAt), lines, leave, await FindArrivalsAsync(commute, cancellationToken),
            date is { } day ? await FindProgressAsync(commute, day, cancellationToken) : null);
    }

    /// <summary>Doesn't save what it finds, because the notifier does that every minute.</summary>
    private async Task<OnTheWayReport?> FindProgressAsync(Commute commute, DateOnly date, CancellationToken cancellationToken)
    {
        if (await waitTracker.UpdateAsync(commute, date, clock.GetTorontoNow(), cancellationToken) is { } wait)
        {
            return ToProgress(wait);
        }

        return commute.HasLeft(date) && commute.Departure is { HasBoarded: true, ArriveAt: { } arriveAt }
            ? new OnTheWayReport(null, arriveAt.ToString(CommuteResponse.TimeFormat, CultureInfo.InvariantCulture), null)
            : null;
    }

    private async Task<ArrivalsReport?> FindArrivalsAsync(Commute commute, CancellationToken cancellationToken)
    {
        var first = commute.Lines[0];
        if (!LineCatalog.HasLiveTimes(first.LineId)
            || first.StopIds.Count < 2
            || pollStatus.Find(LineCatalog.GetFeedRoute(first.LineId)?.Agency) is null)
        {
            return null;
        }

        // Until the end of the trip, because people who leave last still have to walk to the stop.
        if (commute.GetTravelDate(clock.GetTorontoNow(), untilArrival: true) is not { } date)
        {
            return new ArrivalsReport(IsTooEarly: true, []);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var times = (await departures.GetAsync(commute, date, cancellationToken))
            .Select(departure => departure.BoardAt)
            .Where(time => time >= now)
            .Take(MaxArrivals)
            .ToList();
        var trains = (await goTrains.GetTrainsAsync(commute, first, date, cancellationToken))?
            .Where(train => train.BoardAt >= now)
            .Take(MaxArrivals)
            .Select(train => new TrainReport(train.ScheduledAt, train.IsLive ? train.BoardAt : null, train.IsCancelled))
            .ToList();
        return new ArrivalsReport(IsTooEarly: false, times, trains);
    }

    private async Task<LeaveReport?> FindLeaveTimeAsync(Commute commute, CancellationToken cancellationToken)
    {
        var localNow = clock.GetTorontoNow();
        if (commute.Arrival is null || commute.GetTravelDate(localNow, untilArrival: true) is not { } date)
        {
            return null;
        }

        return ToReport(await estimator.EstimateAsync(commute, date, localNow, cancellationToken));
    }

    internal static LeaveReport ToReport(LeaveTime leave) =>
        new(Format(leave.LeaveAt)!, Format(leave.ArriveAt), Format(leave.BoardAt), leave.Late);

    internal static OnTheWayReport ToProgress(LeaveTime wait) => new(Format(wait.BoardAt), Format(wait.ArriveAt), wait.Late);

    private static string? Format(DateTime? time) => time?.ToString(CommuteResponse.TimeFormat, CultureInfo.InvariantCulture);
}
