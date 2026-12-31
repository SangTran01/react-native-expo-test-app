using System.Text.RegularExpressions;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;

namespace CommuteGuardian.Api.Reports;

/// <summary>Decides which alerts are worth telling a commuter about.</summary>
public static partial class AlertRules
{
    // Left out on purpose: elevator outages, surveys, and "ModifiedService", which the TTC
    // uses for planned changes that last for weeks. Unclear effects count as problems,
    // because missing a real one is worse than showing an extra one.
    private static readonly HashSet<string> ProblemEffects =
        ["NoService", "ReducedService", "SignificantDelays", "Detour", "OtherEffect", "UnknownEffect"];

    // These matter only at the stops they list. Delays spread along the line, so they always count.
    private static readonly HashSet<string> LocalEffects = ["NoService", "Detour"];

    public static bool Affects(AlertRecord alert, string routeId, CommuteLine line, DateTime now)
    {
        if (alert.ClearedAt is not null
            || !ProblemEffects.Contains(alert.Effect)
            || !alert.Routes.Contains(routeId)
            || alert.ActiveFrom > now
            || alert.ActiveUntil <= now)
        {
            return false;
        }

        // Many alerts don't list stops, and not every commute knows its own.
        if (LocalEffects.Contains(alert.Effect)
            && alert.Stops.Count > 0
            && line.StopIds.Count > 0
            && !alert.Stops.Intersect(line.StopIds).Any())
        {
            return false;
        }

        var affected = GetDirection(alert.Header);
        return line.Direction is null || affected is null || affected == line.Direction;
    }

    /// <summary>Ranks problems, so that people can be told when one gets worse.</summary>
    public static int GetSeverity(AlertRecord alert) => alert.Effect == "NoService" ? 2 : 1;

    /// <summary>Whether vehicles still come, only later, so that live times allow for the problem.</summary>
    public static bool IsDelay(AlertRecord alert) => alert.Effect is "SignificantDelays" or "ReducedService";

    /// <summary>
    /// Whether live times for a commute's first line allow for every problem there is. If so, they say when to leave.
    /// Problems on later lines, or closures, are a reason to leave early instead.
    /// </summary>
    public static bool AreInLiveTimes(IEnumerable<AlertRecord> alerts, Commute commute, DateTime now) =>
        alerts.All(alert => commute.Lines.Select((line, index) => (line, index)).All(item =>
            LineCatalog.GetTtcRouteId(item.line.LineId) is not { } routeId
            || !Affects(alert, routeId, item.line, now)
            || (item.index == 0 && IsDelay(alert))));

    /// <summary>
    /// Reads the direction from the wording, because the feed has no field for it.
    /// Returns null when both directions are affected.
    /// </summary>
    public static string? GetDirection(string header)
    {
        var directions = DirectionPattern().Matches(header)
            .Select(match => match.Value.ToLowerInvariant())
            .Distinct()
            .ToList();
        return directions.Count == 1 ? directions[0] : null;
    }

    /// <summary>Removes the line's name, and the closing courtesy with anything after it.</summary>
    public static string Summarize(string header) =>
        CourtesyPattern().Replace(LineNamePattern().Replace(header, ""), "").Trim();

    [GeneratedRegex(@"\b(?:north|south|east|west)bound\b", RegexOptions.IgnoreCase)]
    private static partial Regex DirectionPattern();

    [GeneratedRegex(@"^[^:]{1,60}:\s+")]
    private static partial Regex LineNamePattern();

    [GeneratedRegex(@"\s*Thank you for your patience.*$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex CourtesyPattern();
}
