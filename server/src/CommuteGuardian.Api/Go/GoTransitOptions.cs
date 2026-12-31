namespace CommuteGuardian.Api.Go;

/// <summary>How to reach GO Transit's API (https://api.openmetrolinx.com/OpenDataAPI/).</summary>
public sealed class GoTransitOptions
{
    public required Uri BaseUrl { get; init; }

    /// <summary>Set only on the host, never in a file. Without it, GO lines have no live data.</summary>
    public string? ApiKey { get; init; }

    public bool IsEnabled => ApiKey is { Length: > 0 };
}
