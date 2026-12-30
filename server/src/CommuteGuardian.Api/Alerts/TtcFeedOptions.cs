namespace CommuteGuardian.Api.Alerts;

public sealed class TtcFeedOptions
{
    public required Uri AlertsUrl { get; init; }

    /// <summary>When streetcars and buses should reach their stops.</summary>
    public required Uri TripsUrl { get; init; }

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(1);
}
