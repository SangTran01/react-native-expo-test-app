using System.Text.RegularExpressions;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using TransitRealtime;

namespace CommuteGuardian.Api.Go;

/// <summary>
/// Turns what GO publishes into alerts. Its notices are mostly about elevators, moved bus stops and coming timetable
/// changes, so late and cancelled trains come from the live data instead.
/// </summary>
public static partial class GoAlerts
{
    /// <summary>The effect of a notice that is recorded, but that nobody is told about.</summary>
    public const string Information = "Information";

    /// <summary>Starts the ID of alerts about one trip that come from the live data.</summary>
    public const string TripPrefix = "trip-";

    private const string LateEffect = "SignificantDelays";
    private const string CancelledEffect = "NoService";

    // GO's own notices about a problem are for the same day. Planned work is announced much earlier.
    private static readonly TimeSpan NoticeLifetime = TimeSpan.FromHours(12);

    // A train that is only just late, or no longer is, would otherwise open and clear the same alert again and again.
    private static readonly TimeSpan MinDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MinOpenDelay = TimeSpan.FromMinutes(3);

    // The service day continues after midnight.
    private static readonly TimeSpan DayStart = TimeSpan.FromHours(3);

    /// <summary>Whether an alert was worked out from the live data, and so isn't in GO's own words.</summary>
    public static bool IsFromLiveData(AlertRecord alert) => alert.SourceId.StartsWith(TripPrefix, StringComparison.Ordinal);

    public static TransitAlert FromMessage(GoMessage message)
    {
        var posted = message.PostedDateTime is { } time ? GoClient.ParseTime(time) : (DateTime?)null;
        var effect = GetEffect(message);
        return new TransitAlert(
            message.Code,
            Clean(message.SubjectEnglish),
            Clean(message.BodyEnglish),
            effect,
            "UnknownCause",
            Sort(message.Lines?.Select(line => line.Code)),
            Sort(message.Stops?.Select(stop => stop.Code)),
            posted,
            effect == Information ? null : posted + NoticeLifetime,
            $"{message.Category} / {message.SubCategory}",
            Sort(message.Trips?.Select(trip => trip.TripNumber)));
    }

    /// <summary>Lists cancelled trips, trips that skip stops, and late trains.</summary>
    /// <param name="openIds">Source IDs of the alerts that are open now.</param>
    public static IEnumerable<TransitAlert> FromSnapshot(GoSnapshot snapshot, IReadOnlySet<string> openIds, DateTime localNow)
    {
        var day = $"{localNow - DayStart:yyyyMMdd}";
        var updates = snapshot.Trips.DistinctBy(GoTrains.GetNumber).ToDictionary(GoTrains.GetNumber);
        var found = new HashSet<string>();
        foreach (var trip in snapshot.Exceptions)
        {
            // Other numbers, such as "E1806W", stand for the train's equipment and not for a trip.
            var stops = (trip.Stop ?? []).Where(stop => stop.Cancelled).ToList();
            if (!TripNumber().IsMatch(trip.TripNumber) || (!trip.Cancelled && stops.Count == 0) || !found.Add(trip.TripNumber))
            {
                continue;
            }

            var update = updates.GetValueOrDefault(trip.TripNumber);
            var name = trip.TripName is { Length: > 0 } ends ? ends : Describe(trip.TripNumber, update);
            yield return Create(
                trip.TripNumber, day, update, CancelledEffect,
                $"{name} {(trip.Cancelled ? "is cancelled" : $"isn’t stopping at {JoinNames(stops)}")}.",
                trip.Cancelled ? [] : Sort(stops.Select(stop => stop.Code)));
        }

        foreach (var (number, update) in updates.Where(item => !found.Contains(item.Key)))
        {
            if (update.Trip.ScheduleRelationship == TripDescriptor.Types.ScheduleRelationship.Canceled)
            {
                yield return Create(number, day, update, CancelledEffect, $"{Describe(number, update)} is cancelled.", []);
                continue;
            }

            // Buses are often a little late, and there are too many of them to record.
            var delay = GetDelay(update);
            if (LineCatalog.FindGoTrainLine(GoTrains.GetRouteId(update)) is not null
                && delay >= (openIds.Contains(GetId(number, day)) ? MinOpenDelay : MinDelay))
            {
                // In steps of five minutes, so that it isn't an update every time.
                var minutes = Math.Max((int)delay.TotalMinutes / 5 * 5, (int)MinDelay.TotalMinutes);
                yield return Create(
                    number, day, update, LateEffect, $"{Describe(number, update)} is about {minutes} minutes late.", []);
            }
        }
    }

    private static TransitAlert Create(
        string number, string day, TripUpdate? update, string effect, string text, List<string> stops)
    {
        var routeId = update is null ? null : GoTrains.GetRouteId(update);
        var line = LineCatalog.FindGoTrainLine(routeId)?.Name ?? (routeId is null ? "GO Transit" : $"GO {routeId}");
        return new TransitAlert(
            GetId(number, day), $"{line}: {text}", "", effect, "UnknownCause",
            routeId is null ? [] : [routeId], stops, null, null, Category: null, [number]);
    }

    private static string GetId(string number, string day) => $"{TripPrefix}{day}-{number}";

    /// <summary>Describes a trip by its number and destination, because its time depends on the stop.</summary>
    private static string Describe(string number, TripUpdate? update)
    {
        var isTrain = LineCatalog.FindGoTrainLine(update is null ? null : GoTrains.GetRouteId(update)) is not null;
        var headsign = update?.Vehicle?.Label is { } label && label.Split(" - ", 2) is [_, var destination] ? $" to {destination}" : "";
        return $"{(isTrain ? "Train" : "Trip")} {number}{headsign}";
    }

    private static string JoinNames(List<GoStopException> stops)
    {
        const int maxNames = 3;
        var names = string.Join(", ", stops.Take(maxNames).Select(stop => Clean(stop.Name ?? stop.Code)));
        return stops.Count > maxNames ? $"{names} and {stops.Count - maxNames} more stops" : names.TrimEnd('.');
    }

    private static TimeSpan GetDelay(TripUpdate update) =>
        update.StopTimeUpdate.FirstOrDefault() is { } stop
            ? TimeSpan.FromSeconds((stop.Departure ?? stop.Arrival)?.Delay ?? 0)
            : TimeSpan.Zero;

    /// <summary>
    /// GO's categories can't be trusted alone: news about free rides has been posted as a train delay.
    /// So the wording has to fit too.
    /// </summary>
    private static string GetEffect(GoMessage message)
    {
        var kind = message.SubCategory ?? "";
        if (message.Category != "Service Disruption"
            || kind.Contains("Information", StringComparison.OrdinalIgnoreCase)
            || kind.Contains("Bus Stop", StringComparison.OrdinalIgnoreCase)
            || !ProblemWords().IsMatch($"{message.SubjectEnglish} {message.BodyEnglish}"))
        {
            return Information;
        }

        return kind.Contains("Suspen", StringComparison.OrdinalIgnoreCase) ? "NoService"
            : kind.Contains("Cancel", StringComparison.OrdinalIgnoreCase) ? "ReducedService"
            : kind.Contains("Delay", StringComparison.OrdinalIgnoreCase) ? LateEffect
            : "OtherEffect";
    }

    private static List<string> Sort(IEnumerable<string>? codes) =>
        (codes ?? []).Select(code => code.Trim()).Where(code => code.Length > 0).Distinct().Order(StringComparer.Ordinal).ToList();

    private static string Clean(string? text) => Spaces().Replace(text ?? "", " ").Trim();

    [GeneratedRegex(@"\b(?:delay|cancel|suspen|disrupt|held|holding|stopped|not running|no (?:train )?service|behind schedule|minutes late|running late)", RegexOptions.IgnoreCase)]
    private static partial Regex ProblemWords();

    [GeneratedRegex(@"\A[0-9]+\z")]
    private static partial Regex TripNumber();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex Spaces();
}
