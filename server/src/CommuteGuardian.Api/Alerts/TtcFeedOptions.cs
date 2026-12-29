namespace CommuteGuardian.Api.Alerts;

public sealed class TtcFeedOptions
{
    public required Uri AlertsUrl { get; init; }

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(1);
}
