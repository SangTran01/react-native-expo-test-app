using System.Globalization;

namespace CommuteGuardian.Api.Trips;

public sealed class TransitousOptions
{
    public required Uri BaseUrl { get; init; }

    /// <summary>A website or email address, which Transitous asks its users to send.</summary>
    public string? Contact { get; init; }
}

public sealed record Coordinates(double Lat, double Lon);

/// <summary>Finds places and plans trips with Transitous, a community-run service (https://transitous.org/api/).</summary>
public sealed class TransitousClient(HttpClient http)
{
    // Trips are around Toronto, so prefer places near its centre.
    private const string Toronto = "43.6532,-79.3832";

    public async Task<List<TransitousMatch>> FindPlacesAsync(string text, CancellationToken cancellationToken) =>
        await http.GetFromJsonAsync<List<TransitousMatch>>(
            $"v1/geocode?text={Uri.EscapeDataString(text)}&place={Toronto}&placeBias=5&numResults=20", cancellationToken) ?? [];

    /// <param name="arriveBy">Whether the time is when to arrive, not when to leave.</param>
    /// <param name="modes">Such as "SUBWAY,TRAM", or null for every kind of transit.</param>
    public async Task<List<TransitousItinerary>> PlanAsync(
        Coordinates from, Coordinates to, DateTimeOffset time, bool arriveBy, string? modes, CancellationToken cancellationToken)
    {
        // Routed transfers are needed for walks that the timetable data leaves out, such as
        // from the 510 platform to Line 2 at Spadina Station.
        var url = $"v6/plan?fromPlace={Format(from)}&toPlace={Format(to)}&time={time.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}"
            + "&searchWindow=3600&useRoutedTransfers=true&detailedLegs=false"
            + (arriveBy ? "&arriveBy=true" : "")
            + (modes is null ? "" : $"&transitModes={modes}");
        return (await http.GetFromJsonAsync<TransitousPlan>(url, cancellationToken))?.Itineraries ?? [];
    }

    // Four decimals is about 10 metres, which is precise enough to plan a trip.
    private static string Format(Coordinates place) =>
        string.Create(CultureInfo.InvariantCulture, $"{place.Lat:0.####},{place.Lon:0.####}");
}

public sealed record TransitousMatch(string Type, string Name, double Lat, double Lon, List<TransitousArea>? Areas);

public sealed record TransitousArea(string Name, double AdminLevel, bool Default);

public sealed record TransitousPlan(List<TransitousItinerary>? Itineraries);

/// <param name="Duration">In seconds, like the duration of each leg.</param>
public sealed record TransitousItinerary(int Duration, DateTimeOffset StartTime, List<TransitousLeg> Legs)
{
    public DateTimeOffset EndTime => StartTime.AddSeconds(Duration);
}

public sealed record TransitousLeg(
    string Mode,
    int Duration,
    TransitousStop From,
    TransitousStop To,
    List<TransitousStop>? IntermediateStops,
    string? Headsign,
    string? RouteId,
    string? RouteShortName,
    string? RouteLongName,
    string? AgencyName,
    DateTimeOffset? StartTime = null);

public sealed record TransitousStop(string Name, string? StopId);
