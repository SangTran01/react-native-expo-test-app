using System.Text.RegularExpressions;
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

    /// <param name="direction">The commuter's direction, or null for both.</param>
    public static bool Affects(AlertRecord alert, string routeId, string? direction, DateTime now)
    {
        if (alert.ClearedAt is not null
            || !ProblemEffects.Contains(alert.Effect)
            || !alert.Routes.Contains(routeId)
            || alert.ActiveFrom > now
            || alert.ActiveUntil <= now)
        {
            return false;
        }

        var affected = GetDirection(alert.Header);
        return direction is null || affected is null || affected == direction;
    }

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
