using CommuteGuardian.Api.Commutes;

namespace CommuteGuardian.Api.Alerts;

/// <summary>When an agency's data was last read.</summary>
public class AgencyStatus
{
    // Older data than this could hide a problem.
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);

    public DateTime? LastSuccessAt { get; set; }

    public DateTime? LastFailureAt { get; set; }

    public bool IsCurrent(DateTime now) => now - LastSuccessAt <= MaxAge;
}

/// <summary>When the TTC's and GO's alerts were last read, for the health endpoint.</summary>
public sealed class PollStatus : AgencyStatus
{
    /// <summary>Null if there is no key for GO, so it isn't read.</summary>
    public AgencyStatus? Go { get; init; }

    public AgencyStatus? Find(string? agency) => agency switch
    {
        Agencies.Ttc => this,
        Agencies.Go => Go,
        _ => null,
    };
}
