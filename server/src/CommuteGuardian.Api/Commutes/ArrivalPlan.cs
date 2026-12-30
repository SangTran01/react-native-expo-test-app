namespace CommuteGuardian.Api.Commutes;

/// <summary>How a trip was planned to arrive on time. It says how long each part takes, but not where the trip starts.</summary>
public sealed class ArrivalPlan
{
    /// <summary>How early the timetable should get people there, in case something runs late.</summary>
    public static readonly TimeSpan Margin = TimeSpan.FromMinutes(5);

    /// <summary>Toronto local time.</summary>
    public required TimeOnly ArriveBy { get; init; }

    /// <summary>From the start to the first stop.</summary>
    public required int WalkMinutes { get; init; }

    /// <summary>On the first line.</summary>
    public required int RideMinutes { get; init; }

    /// <summary>From getting off the first line to arriving, including waits.</summary>
    public required int RestMinutes { get; init; }
}
