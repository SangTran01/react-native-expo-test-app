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

    /// <summary>Returns how long it takes to arrive after getting off a train or bus the trip was planned with.</summary>
    public int GetMinutesAfter(PlannedRide ride) =>
        Math.Max(WalkMinutes + RideMinutes + RestMinutes - ride.BoardAfterMinutes - ride.RideMinutes, 0);

    /// <summary>Returns how long it takes from getting off the first line to the stop where people get on a later one.</summary>
    public int GetMinutesUntil(PlannedRide ride) =>
        Math.Max(ride.BoardAfterMinutes - ride.WaitMinutes - WalkMinutes - RideMinutes, 0);
}
