namespace CommuteGuardian.Api.Commutes;

public sealed record TransitLine(string Id, string Name, string Agency);

/// <summary>The lines a commute can use.</summary>
public static class LineCatalog
{
    public static IReadOnlyList<TransitLine> Lines { get; } =
    [
        new("ttc-1", "Line 1", "TTC"),
        new("ttc-2", "Line 2", "TTC"),
        new("ttc-4", "Line 4", "TTC"),
        new("ttc-5", "Line 5", "TTC"),
        new("ttc-6", "Line 6", "TTC"),
        new("go-lakeshore-west", "Lakeshore West GO", "GO Transit"),
        new("go-lakeshore-east", "Lakeshore East GO", "GO Transit"),
        new("go-milton", "Milton GO", "GO Transit"),
        new("go-kitchener", "Kitchener GO", "GO Transit"),
        new("go-barrie", "Barrie GO", "GO Transit"),
        new("go-richmond-hill", "Richmond Hill GO", "GO Transit"),
        new("go-stouffville", "Stouffville GO", "GO Transit"),
    ];

    private static readonly HashSet<string> Ids = [.. Lines.Select(line => line.Id)];

    public static bool Contains(string? id) => id is not null && Ids.Contains(id);
}
