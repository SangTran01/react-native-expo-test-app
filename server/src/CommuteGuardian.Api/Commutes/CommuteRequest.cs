using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace CommuteGuardian.Api.Commutes;

/// <param name="Direction">Such as "northbound", or null for both directions.</param>
public sealed record CommuteLineDto(string? Id, string? Direction = null);

/// <summary>What the app sends to create or replace a commute. Times look like "07:45".</summary>
public sealed record CommuteRequest(
    string? Name,
    List<CommuteLineDto?>? Lines,
    List<int>? Days,
    string? LeaveFrom,
    string? LeaveUntil,
    bool Enabled = true)
{
    private const int MaxNameLength = 40;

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
            problems["lines"] = ["Choose at least one line from /api/lines, each once, with one of its directions or none."];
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
            var line = LineCatalog.Find(item?.Id);
            if (line is null
                || lines.Any(other => other.LineId == line.Id)
                || (item!.Direction is not null && !line.Directions.Contains(item.Direction)))
            {
                return false;
            }

            lines.Add(new CommuteLine { LineId = line.Id, Direction = item.Direction });
        }

        return lines.Count > 0;
    }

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
        commute.Lines.Select(line => new CommuteLineDto(line.LineId, line.Direction)).ToList(),
        commute.Days,
        commute.LeaveFrom.ToString(TimeFormat, CultureInfo.InvariantCulture),
        commute.LeaveUntil.ToString(TimeFormat, CultureInfo.InvariantCulture),
        commute.Enabled);
}
