using System.Globalization;
using System.Text.RegularExpressions;
using CommuteGuardian.Api.Commutes;

namespace CommuteGuardian.Api.Trips;

/// <param name="Detail">Where it is, such as "The Annex, Toronto".</param>
public sealed record Place(string Name, string Detail, double Lat, double Lon);

/// <param name="Minutes">The whole trip, including walking and waiting between lines.</param>
/// <param name="LeaveAt">When to leave to arrive on time, such as "07:45". Set, like <paramref name="Arrival"/>, only if that was asked for.</param>
public sealed record RouteOption(
    int Minutes, int WalkMinutes, List<CommuteLineDto> Lines, string? LeaveAt = null, ArrivalPlanDto? Arrival = null);

/// <summary>Turns places into the lines and stops that a commute watches.</summary>
public sealed partial class TripPlanner(TransitousClient transitous, TimeProvider clock)
{
    private const int MaxPlaces = 6;
    private const int MaxLocalOptions = 4;
    private const int MaxRegionalOptions = 2;

    // When a day has no trips, Transitous offers the next ones it knows, even if they are days later.
    private static readonly TimeSpan MaxWait = TimeSpan.FromHours(12);

    // Asked when to arrive, Transitous also offers trips that get there far too early.
    private static readonly TimeSpan MaxEarlier = TimeSpan.FromMinutes(20);

    private const string LocalModes = "SUBWAY,TRAM,BUS";
    private const string TtcPrefix = "ca-on-TTC_";
    private const string GoPrefix = "ca-on-Metrolinx-gotransit_";

    private static readonly Dictionary<string, string> GoTrains = new()
    {
        ["LW"] = "go-lakeshore-west",
        ["LE"] = "go-lakeshore-east",
        ["MI"] = "go-milton",
        ["KI"] = "go-kitchener",
        ["BR"] = "go-barrie",
        ["RH"] = "go-richmond-hill",
        ["ST"] = "go-stouffville",
    };

    public async Task<List<Place>> FindPlacesAsync(string text, CancellationToken cancellationToken)
    {
        var address = StreetAddress.Parse(text);
        return (await transitous.FindPlacesAsync(address?.SearchText ?? text, cancellationToken))
            .Where(match => IsNearToronto(new Coordinates(match.Lat, match.Lon)))
            // Stations are listed again for each platform.
            .Where(match => !match.Name.Contains(" Platform", StringComparison.Ordinal))
            .Select(match => new Place(match.Name, Describe(match.Areas), match.Lat, match.Lon))
            .OrderBy(place => address?.Compare(place) ?? 0)
            .DistinctBy(place => (address is null ? place.Name : StreetAddress.WriteOut(place.Name), place.Detail))
            .Take(MaxPlaces)
            .ToList();
    }

    /// <summary>Finds different ways to make a trip, best first.</summary>
    /// <param name="arriveBy">Whether the time is when to arrive, not when to leave.</param>
    public async Task<List<RouteOption>> PlanAsync(
        Coordinates from, Coordinates to, TimeOnly time, bool arriveBy, CancellationToken cancellationToken)
    {
        if (!IsNearToronto(from) || !IsNearToronto(to))
        {
            return [];
        }

        // When the TTC changes its timetable, Transitous can drop the old one some days before the new one starts.
        var wednesday = NextWednesday();
        var options = await PlanAtAsync(from, to, wednesday.ToDateTime(time), arriveBy, cancellationToken);
        if (!options.Any(UsesTtc))
        {
            var later = await PlanAtAsync(from, to, wednesday.AddDays(7).ToDateTime(time), arriveBy, cancellationToken);
            if (later.Any(UsesTtc))
            {
                return later;
            }
        }

        return options;
    }

    private async Task<List<RouteOption>> PlanAtAsync(
        Coordinates from, Coordinates to, DateTime localTime, bool arriveBy, CancellationToken cancellationToken)
    {
        // Express trains are quick but cost more, and a single search would let them
        // crowd out the TTC. So search without them too.
        var time = new DateTimeOffset(localTime, TorontoTime.Zone.GetUtcOffset(localTime));
        var target = arriveBy ? time - ArrivalPlan.Margin : time;
        var local = transitous.PlanAsync(from, to, target, arriveBy, LocalModes, cancellationToken);
        var all = transitous.PlanAsync(from, to, target, arriveBy, modes: null, cancellationToken);
        await Task.WhenAll(local, all);

        // Compared with the best trip, because some places have a train only once an hour.
        var earliestArrival = local.Result.Concat(all.Result)
            .Where(itinerary => itinerary.Legs.Any(leg => leg.RouteId is not null))
            .Select(itinerary => itinerary.EndTime)
            .DefaultIfEmpty(target)
            .Max() - MaxEarlier;
        TimeOnly? arrival = arriveBy ? TimeOnly.FromDateTime(localTime) : null;
        var localOptions = Rank(local.Result, target, arrival, earliestArrival).Take(MaxLocalOptions).ToList();
        var regionalOptions = Rank(all.Result, target, arrival, earliestArrival)
            .Where(option => localOptions.All(other => GetKey(other) != GetKey(option)))
            .Where(option => option.Lines.Any(line => !IsTtc(line)))
            .Take(MaxRegionalOptions);
        return localOptions.Concat(regionalOptions).OrderBy(GetCost).ToList();
    }

    /// <summary>Keeps one departure for each combination of lines: the last to arrive on time, or else the quickest.</summary>
    private static IEnumerable<RouteOption> Rank(
        IEnumerable<TransitousItinerary> itineraries, DateTimeOffset time, TimeOnly? arriveBy, DateTimeOffset earliestArrival) => itineraries
        .Where(itinerary => (itinerary.StartTime - time).Duration() < MaxWait)
        .Where(itinerary => arriveBy is null || itinerary.EndTime >= earliestArrival)
        .OrderByDescending(itinerary => arriveBy is null ? default : itinerary.StartTime)
        .Select(itinerary => ToOption(itinerary, arriveBy))
        // A commute can hold each line only once.
        .Where(option => option.Lines.Count > 0 && option.Lines.DistinctBy(line => line.Id).Count() == option.Lines.Count)
        .GroupBy(GetKey)
        .Select(group => arriveBy is null ? group.MinBy(option => option.Minutes)! : group.First())
        .OrderBy(GetCost);

    private static bool UsesTtc(RouteOption option) => option.Lines.Any(IsTtc);

    private static bool IsTtc(CommuteLineDto line) => line.Id!.StartsWith("ttc-", StringComparison.Ordinal);

    private static string GetKey(RouteOption option) => string.Join('>', option.Lines.Select(line => line.Id));

    // Most people would travel a little longer to avoid a transfer or a long walk.
    private static double GetCost(RouteOption option) =>
        option.Minutes + (6 * (option.Lines.Count - 1)) + (0.5 * option.WalkMinutes);

    private static RouteOption ToOption(TransitousItinerary itinerary, TimeOnly? arriveBy)
    {
        var option = new RouteOption(
            ToMinutes(itinerary.Duration),
            ToMinutes(itinerary.Legs.Where(leg => leg.Mode == "WALK").Sum(leg => leg.Duration)),
            itinerary.Legs.Where(leg => leg.RouteId is not null).Select(leg => ToLine(leg, FindRide(leg, itinerary))).ToList());
        if (arriveBy is not { } time || option.Lines.Count == 0)
        {
            return option;
        }

        var walk = ToMinutes(itinerary.Legs.TakeWhile(leg => leg.RouteId is null).Sum(leg => leg.Duration));
        var ride = ToMinutes(itinerary.Legs.First(leg => leg.RouteId is not null).Duration);
        return option with
        {
            LeaveAt = Format(TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(itinerary.StartTime, TorontoTime.Zone).DateTime)),
            Arrival = new ArrivalPlanDto(Format(time), walk, ride, Math.Max(option.Minutes - walk - ride, 0)),
        };
    }

    private static string Format(TimeOnly time) => time.ToString(CommuteResponse.TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>Says which GO train or bus was planned with. The TTC comes often enough that it doesn't matter.</summary>
    private static PlannedRideDto? FindRide(TransitousLeg leg, TransitousItinerary itinerary)
    {
        if (!leg.RouteId!.StartsWith(GoPrefix, StringComparison.Ordinal) || leg.StartTime is not { } boardAt)
        {
            return null;
        }

        var before = itinerary.Legs.TakeWhile(other => other != leg).LastOrDefault();
        var reachedAt = before?.StartTime?.AddSeconds(before.Duration) ?? itinerary.StartTime;
        return new PlannedRideDto(
            // From the whole minute that is given as the time to leave.
            (int)(ToMinute(boardAt) - ToMinute(itinerary.StartTime)).TotalMinutes,
            Math.Max((int)(boardAt - reachedAt).TotalMinutes, 0),
            ToMinutes(leg.Duration));
    }

    private static DateTimeOffset ToMinute(DateTimeOffset time) => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMinute));

    private static CommuteLineDto ToLine(TransitousLeg leg, PlannedRideDto? ride)
    {
        List<TransitousStop> stops = [leg.From, .. leg.IntermediateStops ?? [], leg.To];
        var isTtc = leg.RouteId!.StartsWith(TtcPrefix, StringComparison.Ordinal);
        var id = isTtc ? $"ttc-{leg.RouteId[TtcPrefix.Length..]}" : GetOtherId(leg);
        var line = LineCatalog.Find(id);
        var direction = isTtc ? GetDirection(leg, stops) : null;
        return new CommuteLineDto(
            id,
            line is null || line.Directions.Contains(direction) ? direction : null,
            line?.Name ?? GetName(leg, isTtc),
            Shorten(leg.From.Name),
            Shorten(leg.To.Name),
            GetStopIds(stops, isTtc ? TtcPrefix : GoPrefix),
            stops[1..^1].Select(stop => Shorten(stop.Name)).ToList(),
            ride);
    }

    /// <summary>Returns the IDs the agency itself uses, or none for agencies the server reads no data from.</summary>
    private static List<string> GetStopIds(List<TransitousStop> stops, string prefix) => stops
        .Select(stop => stop.StopId)
        .OfType<string>()
        .Where(id => id.StartsWith(prefix, StringComparison.Ordinal))
        .Select(id => id[prefix.Length..])
        .Distinct()
        .ToList();

    private static string GetOtherId(TransitousLeg leg) =>
        leg.AgencyName == "GO Transit" && GoTrains.TryGetValue(leg.RouteShortName ?? "", out var id)
            ? id
            : "other-" + NotIdCharacters().Replace($"{leg.AgencyName} {leg.RouteShortName}".ToLowerInvariant(), "-").Trim('-');

    private static string GetName(TransitousLeg leg, bool isTtc)
    {
        var name = isTtc ? $"{leg.RouteShortName} {leg.RouteLongName}" : $"{leg.AgencyName} {leg.RouteShortName}";
        return name.Length <= CommuteRequest.MaxLineNameLength ? name : name[..CommuteRequest.MaxLineNameLength];
    }

    /// <summary>
    /// Finds the direction the TTC would use in an alert. Subway platforms are named for it. Elsewhere
    /// it starts the headsign. Returns null if it changes on the way, as on Line 1 around Union.
    /// </summary>
    private static string? GetDirection(TransitousLeg leg, List<TransitousStop> stops)
    {
        var platforms = stops
            .Select(stop => PlatformDirection().Match(stop.Name))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value.ToLowerInvariant())
            .Distinct()
            .ToList();
        if (leg.Mode == "SUBWAY" && platforms.Count > 0)
        {
            return platforms.Count == 1 ? platforms[0] : null;
        }

        var headsign = HeadsignDirection().Match(leg.Headsign ?? "");
        return headsign.Success ? $"{headsign.Groups[1].Value.ToLowerInvariant()}bound" : null;
    }

    private static string Shorten(string stopName)
    {
        var name = StopNameEnding().Replace(stopName, "");
        return name.Length <= CommuteRequest.MaxStopNameLength ? name : name[..CommuteRequest.MaxStopNameLength];
    }

    private static string Describe(List<TransitousArea>? areas)
    {
        var city = areas?.FirstOrDefault(area => area.Default)?.Name;
        var neighbourhood = areas?.FirstOrDefault(area => area.AdminLevel == 10)?.Name;
        return string.Join(", ", new[] { neighbourhood, city }.OfType<string>().Distinct());
    }

    // The area that GO Transit serves.
    private static bool IsNearToronto(Coordinates place) =>
        place is { Lat: > 42.9 and < 44.7, Lon: > -80.7 and < -78.2 };

    // A normal working day, because most holidays fall on or near a weekend.
    private DateOnly NextWednesday()
    {
        var today = DateOnly.FromDateTime(clock.GetTorontoNow());
        var daysAhead = ((int)DayOfWeek.Wednesday - (int)today.DayOfWeek + 6) % 7 + 1;
        return today.AddDays(daysAhead);
    }

    private static int ToMinutes(int seconds) => (int)Math.Round(seconds / 60.0);

    [GeneratedRegex(@"\b((?:north|south|east|west)bound) Platform\b", RegexOptions.IgnoreCase)]
    private static partial Regex PlatformDirection();

    [GeneratedRegex(@"^(North|South|East|West) - ")]
    private static partial Regex HeadsignDirection();

    [GeneratedRegex(@" - .*Platform.*$| (?:North|South|East|West) Side$")]
    private static partial Regex StopNameEnding();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotIdCharacters();
}
