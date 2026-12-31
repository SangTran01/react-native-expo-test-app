namespace CommuteGuardian.Api.Commutes;

/// <summary>A line on a commute, and which part of it is used.</summary>
public sealed class CommuteLine
{
    /// <summary>An ID from <see cref="LineCatalog"/>, or another line found by the trip planner.</summary>
    public required string LineId { get; init; }

    /// <summary>Set only for lines that aren't in <see cref="LineCatalog"/>.</summary>
    public string? Name { get; init; }

    /// <summary>Such as "northbound", or null to watch both directions.</summary>
    public string? Direction { get; init; }

    /// <summary>Name of the stop to get on at, if known.</summary>
    public string? From { get; init; }

    /// <summary>Name of the stop to get off at, if known.</summary>
    public string? To { get; init; }

    /// <summary>Names of the stops in between, if known.</summary>
    public List<string>? Via { get; init; }

    /// <summary>The agency's stop IDs from getting on to getting off, or empty to watch the whole line.</summary>
    public List<string> StopIds { get; init; } = [];

    /// <summary>Set only for lines that run so seldom that it matters which one people catch.</summary>
    public PlannedRide? Ride { get; init; }
}

/// <summary>Which train or bus a trip was planned with, and how it fits in.</summary>
public sealed class PlannedRide
{
    /// <summary>From leaving to when it departs.</summary>
    public required int BoardAfterMinutes { get; init; }

    /// <summary>How long people wait for it at the stop.</summary>
    public required int WaitMinutes { get; init; }

    public required int RideMinutes { get; init; }
}
