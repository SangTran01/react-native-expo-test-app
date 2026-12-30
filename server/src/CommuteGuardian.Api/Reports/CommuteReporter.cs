using System.Globalization;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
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
public sealed record LeaveReport(string LeaveAt, string? ArriveAt, string? BoardAt);

/// <param name="CheckedAt">When the TTC feed was last read successfully.</param>
/// <param name="Leave">Set only for a trip planned to arrive on time, from 30 minutes before it usually starts.</param>
public sealed record CommuteReport(DateTime? CheckedAt, List<LineReport> Lines, LeaveReport? Leave);

/// <summary>Reports the current state of every line on a commute.</summary>
public sealed class CommuteReporter(AppDbContext db, PollStatus pollStatus, LeaveTimeEstimator estimator, TimeProvider clock)
{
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

        return new CommuteReport(checkedAt, commute.Lines.Select(line =>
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
        }).ToList(), await FindLeaveTimeAsync(commute, cancellationToken));
    }

    private async Task<LeaveReport?> FindLeaveTimeAsync(Commute commute, CancellationToken cancellationToken)
    {
        var localNow = clock.GetTorontoNow();
        if (commute.Arrival is null || commute.GetTravelDate(localNow) is not { } date)
        {
            return null;
        }

        var leave = await estimator.EstimateAsync(commute, date, localNow, cancellationToken);
        return new LeaveReport(Format(leave.LeaveAt)!, Format(leave.ArriveAt), Format(leave.BoardAt));
    }

    private static string? Format(DateTime? time) => time?.ToString(CommuteResponse.TimeFormat, CultureInfo.InvariantCulture);
}
