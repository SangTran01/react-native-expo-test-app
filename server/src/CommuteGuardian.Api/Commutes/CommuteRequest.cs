using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CommuteGuardian.Api.Commutes;

/// <param name="Direction">Such as "northbound", or null for both directions.</param>
/// <param name="Name">Always set in responses. In requests, needed only for lines that aren't in /api/lines.</param>
/// <param name="Via">Names of the stops between <paramref name="From"/> and <paramref name="To"/>, or null if they aren't known.</param>
/// <param name="StopIds">Stops the commute passes, as the agency numbers them, or empty to watch the whole line.</param>
/// <param name="Ride">See <see cref="PlannedRide"/>. Send back what the route search gave.</param>
public sealed record CommuteLineDto(
    string? Id,
    string? Direction = null,
    string? Name = null,
    string? From = null,
    string? To = null,
    List<string>? StopIds = null,
    List<string>? Via = null,
    PlannedRideDto? Ride = null);

public sealed record PlannedRideDto(int BoardAfterMinutes, int WaitMinutes, int RideMinutes)
{
    public static PlannedRideDto? From(PlannedRide? ride) =>
        ride is null ? null : new PlannedRideDto(ride.BoardAfterMinutes, ride.WaitMinutes, ride.RideMinutes);
}

/// <summary>How long each part of a trip takes, for one planned to arrive on time. See <see cref="ArrivalPlan"/>.</summary>
public sealed record ArrivalPlanDto(string? ArriveBy, int WalkMinutes, int RideMinutes, int RestMinutes);

/// <summary>What the app sends to create or replace a commute. Times look like "07:45".</summary>
public sealed partial record CommuteRequest(
    string? Name,
    List<CommuteLineDto?>? Lines,
    List<int>? Days,
    string? LeaveFrom,
    string? LeaveUntil,
    bool Enabled = true,
    ArrivalPlanDto? Arrival = null,
    int? RemindMinutes = null)
{
    public const int MaxLineNameLength = 60;
    public const int MaxStopNameLength = 100;

    private const int MaxNameLength = 40;
    private const int MaxLines = 8;
    private const int MaxStops = 200;
    private const int MaxPartMinutes = 300;

    // Reminders are sent only while a commute is watched, which starts 30 minutes before leaving.
    private const int MaxRemindMinutes = 20;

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

        if (!TryGetArrival(from, out var arrival))
        {
            problems["arrival"] = ["Enter a time to arrive by that is after the time to leave, and how long each part takes."];
        }

        if (RemindMinutes is < 1 or > MaxRemindMinutes)
        {
            problems["remindMinutes"] = [$"Choose from 1 to {MaxRemindMinutes} minutes."];
        }

        var valid = problems.Count == 0;
        details = valid ? new CommuteDetails(name, lines, days, from, until, Enabled, arrival, RemindMinutes) : null;
        errors = valid ? null : problems;
        return valid;
    }

    private bool TryGetArrival(TimeOnly leaveFrom, out ArrivalPlan? arrival)
    {
        arrival = null;
        if (Arrival is null)
        {
            return true;
        }

        int[] parts = [Arrival.WalkMinutes, Arrival.RideMinutes, Arrival.RestMinutes];
        if (!TryParseTime(Arrival.ArriveBy, out var arriveBy)
            || arriveBy <= leaveFrom
            || parts.Any(minutes => minutes is < 0 or > MaxPartMinutes))
        {
            return false;
        }

        arrival = new ArrivalPlan
        {
            ArriveBy = arriveBy,
            WalkMinutes = Arrival.WalkMinutes,
            RideMinutes = Arrival.RideMinutes,
            RestMinutes = Arrival.RestMinutes,
        };
        return true;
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
                Via = item.Via,
                StopIds = item.StopIds ?? [],
                Ride = item.Ride is { } ride
                    ? new PlannedRide
                    {
                        BoardAfterMinutes = ride.BoardAfterMinutes,
                        WaitMinutes = ride.WaitMinutes,
                        RideMinutes = ride.RideMinutes,
                    }
                    : null,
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
            && (item.Via is null || (item.Via.Count <= MaxStops && item.Via.All(name => name is { Length: > 0 and <= MaxStopNameLength })))
            && (item.Ride is not { } ride
                || new[] { ride.BoardAfterMinutes, ride.WaitMinutes, ride.RideMinutes }.All(minutes => minutes is >= 0 and <= MaxPartMinutes))
            && (item.StopIds is null || (item.StopIds.Count <= MaxStops && item.StopIds.All(id => StopId().IsMatch(id ?? ""))));
    }

    // Buses, and lines from agencies that have no live data here.
    [GeneratedRegex(@"\A(?:ttc-[0-9]{1,3}|other-[a-z0-9-]{1,60})\z")]
    private static partial Regex OtherLineId();

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,20}\z")]
    private static partial Regex StopId();

    internal static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, CommuteResponse.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}

/// <param name="ArriveAt">When the trip should end, such as "08:45", or null if that isn't known.</param>
/// <param name="LeftAt">When they left, or null for now. It is earlier if the phone was offline.</param>
public sealed record DepartureRequest(string? ArriveAt, DateTimeOffset? LeftAt = null);

/// <summary>A request that has passed validation.</summary>
public sealed record CommuteDetails(
    string Name,
    List<CommuteLine> Lines,
    List<int> Days,
    TimeOnly LeaveFrom,
    TimeOnly LeaveUntil,
    bool Enabled,
    ArrivalPlan? Arrival,
    int? RemindMinutes);

public sealed record CommuteResponse(
    Guid Id,
    string Name,
    List<CommuteLineDto> Lines,
    List<int> Days,
    string LeaveFrom,
    string LeaveUntil,
    bool Enabled,
    ArrivalPlanDto? Arrival,
    int? RemindMinutes)
{
    public const string TimeFormat = "HH:mm";

    public static CommuteResponse From(Commute commute) => new(
        commute.Id,
        commute.Name,
        commute.Lines
            .Select(line => new CommuteLineDto(
                line.LineId, line.Direction, LineCatalog.GetName(line), line.From, line.To, line.StopIds, line.Via,
                PlannedRideDto.From(line.Ride)))
            .ToList(),
        commute.Days,
        commute.LeaveFrom.ToString(TimeFormat, CultureInfo.InvariantCulture),
        commute.LeaveUntil.ToString(TimeFormat, CultureInfo.InvariantCulture),
        commute.Enabled,
        commute.Arrival is { } plan
            ? new ArrivalPlanDto(
                plan.ArriveBy.ToString(TimeFormat, CultureInfo.InvariantCulture), plan.WalkMinutes, plan.RideMinutes, plan.RestMinutes)
            : null,
        commute.RemindMinutes);
}
