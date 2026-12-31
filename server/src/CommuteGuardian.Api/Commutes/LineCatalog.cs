namespace CommuteGuardian.Api.Commutes;

/// <summary>The agencies whose data the server reads.</summary>
public static class Agencies
{
    public const string Ttc = "TTC";
    public const string Go = "GO";

    public static string GetName(string agency) => agency == Go ? "GO Transit" : "the TTC";
}

/// <param name="RouteId">What the agency calls the line in its data. Different agencies can use the same one.</param>
public sealed record FeedRoute(string Agency, string RouteId);

/// <param name="Directions">Words the agency uses for each direction, or none if they can't be chosen yet.</param>
public sealed record TransitLine(string Id, string Name, string Agency, string[] Directions);

/// <summary>The lines people can choose by hand. Planned trips can use others, such as buses.</summary>
public static class LineCatalog
{
    private const string TtcPrefix = "ttc-";
    private const string GoBusPrefix = "other-go-transit-";

    private static readonly Dictionary<string, string> GoTrainRoutes = new()
    {
        ["go-lakeshore-west"] = "LW",
        ["go-lakeshore-east"] = "LE",
        ["go-milton"] = "MI",
        ["go-kitchener"] = "GT",
        ["go-barrie"] = "BR",
        ["go-richmond-hill"] = "RH",
        ["go-stouffville"] = "ST",
    };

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

    /// <summary>Returns where to look for a line's data, or null if the server reads none for it.</summary>
    public static FeedRoute? GetFeedRoute(string id) =>
        GetTtcRouteId(id) is { } ttcRouteId ? new FeedRoute(Agencies.Ttc, ttcRouteId)
        : GoTrainRoutes.TryGetValue(id, out var trainRouteId) ? new FeedRoute(Agencies.Go, trainRouteId)
        : id.StartsWith(GoBusPrefix, StringComparison.Ordinal) ? new FeedRoute(Agencies.Go, id[GoBusPrefix.Length..].ToUpperInvariant())
        : null;

    /// <summary>Returns the line for a GO train's route ID, such as "LW".</summary>
    public static TransitLine? FindGoTrainLine(string? routeId) =>
        routeId is null ? null : Find(GoTrainRoutes.FirstOrDefault(route => route.Value == routeId).Key);

    /// <summary>Whether the agency predicts when it reaches each stop. The TTC's feed for that has no subway or LRT lines.</summary>
    public static bool HasLiveTimes(string id) =>
        GetFeedRoute(id) is { } route && !(route.Agency == Agencies.Ttc && RapidTransit.Contains(route.RouteId));

    private static TransitLine Ttc(string routeId, string name, string[] directions) =>
        new(TtcPrefix + routeId, name, "TTC", directions);

    private static TransitLine Go(string id, string name) => new($"go-{id}", name, "GO Transit", []);
}
