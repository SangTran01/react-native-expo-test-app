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

/// <param name="CheckedAt">When the TTC feed was last read successfully.</param>
public sealed record CommuteReport(DateTime? CheckedAt, List<LineReport> Lines);

/// <summary>Reports the current state of every line on a commute.</summary>
public sealed class CommuteReporter(AppDbContext db, PollStatus pollStatus, TimeProvider clock)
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
        }).ToList());
    }
}
