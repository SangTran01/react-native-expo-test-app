namespace CommuteGuardian.Api.Commutes;

/// <param name="Directions">Words the agency uses for each direction, or none if they can't be chosen yet.</param>
public sealed record TransitLine(string Id, string Name, string Agency, string[] Directions);

/// <summary>The lines people can choose by hand. Planned trips can use others, such as buses.</summary>
public static class LineCatalog
{
    private const string TtcPrefix = "ttc-";

    private static readonly string[] RapidTransit = ["1", "2", "4", "5", "6"];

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

    public static string GetName(CommuteLine line) => Find(line.LineId)?.Name ?? line.Name ?? line.LineId;

    /// <summary>Returns the line's route ID in the TTC feed, or null if it isn't a TTC line.</summary>
    public static string? GetTtcRouteId(string id) =>
        id.StartsWith(TtcPrefix, StringComparison.Ordinal) ? id[TtcPrefix.Length..] : null;

    /// <summary>Whether the TTC predicts when it reaches each stop. The feed that does has no subway or LRT lines.</summary>
    public static bool HasLiveTimes(string id) => GetTtcRouteId(id) is { } routeId && !RapidTransit.Contains(routeId);

    private static TransitLine Ttc(string routeId, string name, string[] directions) =>
        new(TtcPrefix + routeId, name, "TTC", directions);

    private static TransitLine Go(string id, string name) => new($"go-{id}", name, "GO Transit", []);
}
