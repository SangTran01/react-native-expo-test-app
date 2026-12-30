namespace CommuteGuardian.Api.Commutes;

/// <param name="Directions">Words the agency uses for each direction, or none if they can't be chosen yet.</param>
/// <param name="TtcRouteId">The line's route ID in the TTC feed, or null if it isn't a TTC line.</param>
public sealed record TransitLine(string Id, string Name, string Agency, string[] Directions, string? TtcRouteId = null);

/// <summary>The lines a commute can use.</summary>
public static class LineCatalog
{
    private static readonly string[] NorthSouth = ["northbound", "southbound"];
    private static readonly string[] EastWest = ["eastbound", "westbound"];

    public static IReadOnlyList<TransitLine> Lines { get; } =
    [
        Ttc("1", "Line 1", NorthSouth),
        Ttc("2", "Line 2", EastWest),
        Ttc("4", "Line 4", EastWest),
        Ttc("5", "Line 5", EastWest),
        Ttc("6", "Line 6", EastWest),
        Ttc("501", "501 Queen", EastWest),
        Ttc("503", "503 Kingston Rd", EastWest),
        Ttc("504", "504 King", EastWest),
        Ttc("505", "505 Dundas", EastWest),
        Ttc("506", "506 Carlton", EastWest),
        Ttc("507", "507 Long Branch", EastWest),
        Ttc("509", "509 Harbourfront", EastWest),
        Ttc("510", "510 Spadina", NorthSouth),
        Ttc("511", "511 Bathurst", NorthSouth),
        Ttc("512", "512 St Clair", EastWest),
        Go("lakeshore-west", "Lakeshore West GO"),
        Go("lakeshore-east", "Lakeshore East GO"),
        Go("milton", "Milton GO"),
        Go("kitchener", "Kitchener GO"),
        Go("barrie", "Barrie GO"),
        Go("richmond-hill", "Richmond Hill GO"),
        Go("stouffville", "Stouffville GO"),
    ];

    private static readonly Dictionary<string, TransitLine> ById = Lines.ToDictionary(line => line.Id);

    public static TransitLine? Find(string? id) => id is null ? null : ById.GetValueOrDefault(id);

    private static TransitLine Ttc(string routeId, string name, string[] directions) =>
        new($"ttc-{routeId}", name, "TTC", directions, routeId);

    private static TransitLine Go(string id, string name) => new($"go-{id}", name, "GO Transit", []);
}
