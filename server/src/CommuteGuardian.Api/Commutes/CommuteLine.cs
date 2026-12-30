namespace CommuteGuardian.Api.Commutes;

/// <summary>A line on a commute, and which way it is travelled.</summary>
public sealed class CommuteLine
{
    /// <summary>An ID from <see cref="LineCatalog"/>.</summary>
    public required string LineId { get; init; }

    /// <summary>Such as "northbound", or null to watch both directions.</summary>
    public string? Direction { get; init; }
}
