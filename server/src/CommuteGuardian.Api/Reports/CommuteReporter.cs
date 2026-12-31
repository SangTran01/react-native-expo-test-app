using System.Globalization;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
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

public sealed record LineReport(string Id, string Name, string? Direction, LineStatus Status, List<string> Problems);

/// <summary>When to leave for the trip about to start. Times are Toronto local time, such as "07:45".</summary>
/// <param name="ArriveAt">When the trip should end, if live times are known.</param>
/// <param name="BoardAt">When the first streetcar or bus is due, if live times are known.</param>
/// <param name="Late">Why the trip would end too late, or null if it wouldn't.</param>
/// <param name="AllowsForProblems">Whether there are problems, but only delays that the live times allow for.</param>
public sealed record LeaveReport(
    string LeaveAt, string? ArriveAt, string? BoardAt, LateReport? Late = null, bool AllowsForProblems = false);

/// <summary>When the next streetcars or buses should reach the stop where a commute starts.</summary>
/// <param name="IsTooEarly">Whether the trip is too far off for these to matter, so they weren't looked up.</param>
/// <param name="Times">In UTC, soonest first. Empty if the TTC gives none.</param>
public sealed record ArrivalsReport(bool IsTooEarly, List<DateTime> Times);

/// <param name="CheckedAt">When the TTC feed was last read successfully.</param>
/// <param name="Leave">Set only for a trip planned to arrive on time, from 30 minutes before it usually starts.</param>
/// <param name="Arrivals">Null if the first line has no live times, or its stop isn't known.</param>
public sealed record CommuteReport(DateTime? CheckedAt, List<LineReport> Lines, LeaveReport? Leave, ArrivalsReport? Arrivals);

/// <summary>Reports the current state of every line on a commute.</summary>
public sealed class CommuteReporter(
    AppDbContext db, PollStatus pollStatus, LeaveTimeEstimator estimator, LiveTripFeed live, TimeProvider clock)
{
    private const int MaxArrivals = 3;

    // Older data than this could hide a problem, so it isn't reported as "ok".
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);

    public async Task<CommuteReport> CreateAsync(Commute commute, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var checkedAt = pollStatus.LastSuccessAt;
        var isCurrent = now - checkedAt <= MaxAge;
        var alerts = await db.Alerts.AsNoTracking()
            .Where(alert => alert.ClearedAt == null)
            .OrderByDescending(alert => alert.FirstSeenAt)
            .ToListAsync(cancellationToken);

        var lines = commute.Lines.Select(line =>
        {
            var name = LineCatalog.GetName(line);
            if (!isCurrent || LineCatalog.GetTtcRouteId(line.LineId) is not { } routeId)
            {
                return new LineReport(line.LineId, name, line.Direction, LineStatus.Unavailable, []);
            }

            var problems = alerts
                .Where(alert => AlertRules.Affects(alert, routeId, line, now))
                .Select(alert => AlertRules.Summarize(alert.Header))
                .Distinct()
                .ToList();
            var status = problems.Count == 0 ? LineStatus.Ok : LineStatus.Problem;
            return new LineReport(line.LineId, name, line.Direction, status, problems);
        }).ToList();
        var leave = await FindLeaveTimeAsync(commute, cancellationToken);
        if (leave?.BoardAt is not null && lines.Any(line => line.Status == LineStatus.Problem))
        {
            leave = leave with { AllowsForProblems = AlertRules.AreInLiveTimes(alerts, commute, now) };
        }

        return new CommuteReport(checkedAt, lines, leave, await FindArrivalsAsync(commute, cancellationToken));
    }

    private async Task<ArrivalsReport?> FindArrivalsAsync(Commute commute, CancellationToken cancellationToken)
    {
        var first = commute.Lines[0];
        if (!LineCatalog.HasLiveTimes(first.LineId) || first.StopIds.Count < 2)
        {
            return null;
        }

        // Until the end of the trip, because people who leave last still have to walk to the stop.
        if (commute.GetTravelDate(clock.GetTorontoNow(), untilArrival: true) is null)
        {
            return new ArrivalsReport(IsTooEarly: true, []);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var departures = await live.GetDeparturesAsync(first, cancellationToken);
        return new ArrivalsReport(
            IsTooEarly: false,
            departures.Select(departure => departure.BoardAt).Where(time => time >= now).Take(MaxArrivals).ToList());
    }

    private async Task<LeaveReport?> FindLeaveTimeAsync(Commute commute, CancellationToken cancellationToken)
    {
        var localNow = clock.GetTorontoNow();
        if (commute.Arrival is null || commute.GetTravelDate(localNow) is not { } date)
        {
            return null;
        }

        var leave = await estimator.EstimateAsync(commute, date, localNow, cancellationToken);
        return new LeaveReport(Format(leave.LeaveAt)!, Format(leave.ArriveAt), Format(leave.BoardAt), leave.Late);
    }

    private static string? Format(DateTime? time) => time?.ToString(CommuteResponse.TimeFormat, CultureInfo.InvariantCulture);
}
