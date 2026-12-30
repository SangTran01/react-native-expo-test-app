using System.Text.RegularExpressions;
using CommuteGuardian.Api.Commutes;

namespace CommuteGuardian.Api.Trips;

/// <param name="Detail">Where it is, such as "The Annex, Toronto".</param>
public sealed record Place(string Name, string Detail, double Lat, double Lon);

/// <param name="Minutes">The whole trip, including walking and waiting between lines.</param>
public sealed record RouteOption(int Minutes, int WalkMinutes, List<CommuteLineDto> Lines);

/// <summary>Turns places into the lines and stops that a commute watches.</summary>
public sealed partial class TripPlanner(TransitousClient transitous, TimeProvider clock)
{
    private const int MaxPlaces = 6;
    private const int MaxLocalOptions = 4;
    private const int MaxRegionalOptions = 2;

    // When a day has no trips, Transitous offers the next ones it knows, even if they are days later.
    private static readonly TimeSpan MaxWait = TimeSpan.FromHours(12);

    private const string LocalModes = "SUBWAY,TRAM,BUS";
    private const string TtcPrefix = "ca-on-TTC_";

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

    public async Task<List<Place>> FindPlacesAsync(string text, CancellationToken cancellationToken) =>
        (await transitous.FindPlacesAsync(text, cancellationToken))
            .Where(match => IsNearToronto(new Coordinates(match.Lat, match.Lon)))
            // Stations are listed again for each platform.
            .Where(match => !match.Name.Contains(" Platform", StringComparison.Ordinal))
            .Select(match => new Place(match.Name, Describe(match.Areas), match.Lat, match.Lon))
            .DistinctBy(place => (place.Name, place.Detail))
            .Take(MaxPlaces)
            .ToList();

    /// <summary>Finds different ways to make a trip, best first.</summary>
    public async Task<List<RouteOption>> PlanAsync(
        Coordinates from, Coordinates to, TimeOnly leaveAt, CancellationToken cancellationToken)
    {
        if (!IsNearToronto(from) || !IsNearToronto(to))
        {
            return [];
        }

        // When the TTC changes its timetable, Transitous can drop the old one some days before the new one starts.
        var wednesday = NextWednesday();
        var options = await PlanAtAsync(from, to, wednesday.ToDateTime(leaveAt), cancellationToken);
        if (!options.Any(UsesTtc))
        {
            var later = await PlanAtAsync(from, to, wednesday.AddDays(7).ToDateTime(leaveAt), cancellationToken);
            if (later.Any(UsesTtc))
            {
                return later;
            }
        }

        return options;
    }

    private async Task<List<RouteOption>> PlanAtAsync(
        Coordinates from, Coordinates to, DateTime localTime, CancellationToken cancellationToken)
    {
        // Express trains are quick but cost more, and a single search would let them
        // crowd out the TTC. So search without them too.
        var time = new DateTimeOffset(localTime, TorontoTime.Zone.GetUtcOffset(localTime));
        var local = transitous.PlanAsync(from, to, time, LocalModes, cancellationToken);
        var all = transitous.PlanAsync(from, to, time, modes: null, cancellationToken);
        await Task.WhenAll(local, all);

        var localOptions = Rank(local.Result, time).Take(MaxLocalOptions).ToList();
        var regionalOptions = Rank(all.Result, time)
            .Where(option => localOptions.All(other => GetKey(other) != GetKey(option)))
            .Where(option => option.Lines.Any(line => !IsTtc(line)))
            .Take(MaxRegionalOptions);
        return localOptions.Concat(regionalOptions).OrderBy(GetCost).ToList();
    }

    /// <summary>Keeps the quickest departure for each combination of lines.</summary>
    private static IEnumerable<RouteOption> Rank(IEnumerable<TransitousItinerary> itineraries, DateTimeOffset time) => itineraries
        .Where(itinerary => itinerary.StartTime - time < MaxWait)
        .Select(ToOption)
        // A commute can hold each line only once.
        .Where(option => option.Lines.Count > 0 && option.Lines.DistinctBy(line => line.Id).Count() == option.Lines.Count)
        .GroupBy(GetKey)
        .Select(group => group.MinBy(option => option.Minutes)!)
        .OrderBy(GetCost);

    private static bool UsesTtc(RouteOption option) => option.Lines.Any(IsTtc);

    private static bool IsTtc(CommuteLineDto line) => line.Id!.StartsWith("ttc-", StringComparison.Ordinal);

    private static string GetKey(RouteOption option) => string.Join('>', option.Lines.Select(line => line.Id));

    // Most people would travel a little longer to avoid a transfer or a long walk.
    private static double GetCost(RouteOption option) =>
        option.Minutes + (6 * (option.Lines.Count - 1)) + (0.5 * option.WalkMinutes);

    private static RouteOption ToOption(TransitousItinerary itinerary) => new(
        ToMinutes(itinerary.Duration),
        ToMinutes(itinerary.Legs.Where(leg => leg.Mode == "WALK").Sum(leg => leg.Duration)),
        itinerary.Legs.Where(leg => leg.RouteId is not null).Select(ToLine).ToList());

    private static CommuteLineDto ToLine(TransitousLeg leg)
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
            isTtc ? stops.Select(stop => stop.StopId?.Replace(TtcPrefix, "")).OfType<string>().Distinct().ToList() : []);
    }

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
