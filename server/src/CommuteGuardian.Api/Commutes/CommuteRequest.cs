using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CommuteGuardian.Api.Commutes;

/// <param name="Direction">Such as "northbound", or null for both directions.</param>
/// <param name="Name">Always set in responses. In requests, needed only for lines that aren't in /api/lines.</param>
/// <param name="StopIds">TTC stops the commute passes, or empty to watch the whole line.</param>
public sealed record CommuteLineDto(
    string? Id,
    string? Direction = null,
    string? Name = null,
    string? From = null,
    string? To = null,
    List<string>? StopIds = null);

/// <summary>What the app sends to create or replace a commute. Times look like "07:45".</summary>
public sealed partial record CommuteRequest(
    string? Name,
    List<CommuteLineDto?>? Lines,
    List<int>? Days,
    string? LeaveFrom,
    string? LeaveUntil,
    bool Enabled = true)
{
    public const int MaxLineNameLength = 60;
    public const int MaxStopNameLength = 100;

    private const int MaxNameLength = 40;
    private const int MaxLines = 8;
    private const int MaxStops = 200;

    private static readonly string[] AnyDirection = ["northbound", "southbound", "eastbound", "westbound"];

    /// <summary>Checks and tidies the request. Exactly one of the outputs is set.</summary>
    public bool TryGetDetails(
        [NotNullWhen(true)] out CommuteDetails? details,
        [NotNullWhen(false)] out Dictionary<string, string[]>? errors)
    {
        var problems = new Dictionary<string, string[]>();
        var name = Name?.Trim() ?? "";
        var days = Days?.Distinct().Order().ToList() ?? [];

        if (name.Length is 0 or > MaxNameLength)
        {
            problems["name"] = [$"Enter a name of up to {MaxNameLength} characters."];
        }

        if (!TryGetLines(out var lines))
        {
            problems["lines"] = ["Choose at least one line, each once, with one of its directions or none."];
        }

        if (days.Count == 0 || days.Any(day => day is < 1 or > 7))
        {
            problems["days"] = ["Choose at least one day, from 1 (Monday) to 7 (Sunday)."];
        }

        if (!TryParseTime(LeaveFrom, out var from))
        {
            problems["leaveFrom"] = ["Enter a time such as 07:45."];
        }

        if (!TryParseTime(LeaveUntil, out var until))
        {
            problems["leaveUntil"] = ["Enter a time such as 08:15."];
        }
        else if (!problems.ContainsKey("leaveFrom") && until <= from)
        {
            problems["leaveUntil"] = ["The latest time must be after the earliest time."];
        }

        var valid = problems.Count == 0;
        details = valid ? new CommuteDetails(name, lines, days, from, until, Enabled) : null;
        errors = valid ? null : problems;
        return valid;
    }

    private bool TryGetLines(out List<CommuteLine> lines)
    {
        lines = [];
        foreach (var item in Lines ?? [])
        {
            if (item is null || !IsValid(item) || lines.Any(other => other.LineId == item.Id))
            {
                return false;
            }

            lines.Add(new CommuteLine
            {
                LineId = item.Id!,
                Name = LineCatalog.Find(item.Id) is null ? item.Name : null,
                Direction = item.Direction,
                From = item.From,
                To = item.To,
                StopIds = item.StopIds ?? [],
            });
        }

        return lines.Count is > 0 and <= MaxLines;
    }

    private static bool IsValid(CommuteLineDto item)
    {
        var line = LineCatalog.Find(item.Id);
        var isKnown = line is not null
            || (OtherLineId().IsMatch(item.Id ?? "") && item.Name is { Length: > 0 and <= MaxLineNameLength });
        return isKnown
            && (item.Direction is null || (line?.Directions ?? AnyDirection).Contains(item.Direction))
            && item.From is not { Length: > MaxStopNameLength }
            && item.To is not { Length: > MaxStopNameLength }
            && (item.StopIds is null || (item.StopIds.Count <= MaxStops && item.StopIds.All(id => StopId().IsMatch(id ?? ""))));
    }

    // TTC buses, and lines from other agencies that have no live data yet.
    [GeneratedRegex(@"\A(?:ttc-[0-9]{1,3}|other-[a-z0-9-]{1,60})\z")]
    private static partial Regex OtherLineId();

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,20}\z")]
    private static partial Regex StopId();

    private static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, CommuteResponse.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}

/// <summary>A request that has passed validation.</summary>
public sealed record CommuteDetails(
    string Name, List<CommuteLine> Lines, List<int> Days, TimeOnly LeaveFrom, TimeOnly LeaveUntil, bool Enabled);

public sealed record CommuteResponse(
    Guid Id, string Name, List<CommuteLineDto> Lines, List<int> Days, string LeaveFrom, string LeaveUntil, bool Enabled)
{
    public const string TimeFormat = "HH:mm";

    public static CommuteResponse From(Commute commute) => new(
        commute.Id,
        commute.Name,
        commute.Lines
            .Select(line => new CommuteLineDto(
                line.LineId, line.Direction, LineCatalog.GetName(line), line.From, line.To, line.StopIds))
            .ToList(),
        commute.Days,
        commute.LeaveFrom.ToString(TimeFormat, CultureInfo.InvariantCulture),
        commute.LeaveUntil.ToString(TimeFormat, CultureInfo.InvariantCulture),
        commute.Enabled);
}
