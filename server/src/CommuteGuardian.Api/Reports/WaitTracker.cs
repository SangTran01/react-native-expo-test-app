using CommuteGuardian.Api.Commutes;

namespace CommuteGuardian.Api.Reports;

/// <summary>Follows the streetcar, bus or train that people are waiting for after they said they left.</summary>
public sealed class WaitTracker(LeaveTimeEstimator estimator)
{
    // Vehicles leave the live data once they have been at a stop, and can come a little early between two reads.
    private static readonly TimeSpan MaxEarly = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Updates the commute's departure from live times. Returns the vehicle people are waiting for and when they should arrive
    /// with it, or null if they are most likely on it already, or nothing is known.
    /// </summary>
    public async Task<LeaveTime?> UpdateAsync(Commute commute, DateOnly date, DateTime localNow, CancellationToken cancellationToken)
    {
        if (!commute.HasLeft(date) || commute.Departure is not { HasBoarded: false } departure)
        {
            return null;
        }

        var (next, isStillToCome) = await estimator.EstimateWaitAsync(
            commute, date, TorontoTime.FromUtc(departure.LeftAt), departure.TripId, localNow, cancellationToken);
        if (departure.TripId is not null && !isStillToCome
            && departure.DueAt <= TorontoTime.ToUtc(localNow) + MaxEarly)
        {
            departure.HasBoarded = true;
            return null;
        }

        if (next is null)
        {
            return null;
        }

        departure.TripId = next.TripId;
        departure.DueAt = TorontoTime.ToUtc(next.BoardAt!.Value);
        departure.ToldDueAt ??= departure.DueAt;
        if (next.ArriveAt is { } arriveAt && DateOnly.FromDateTime(arriveAt) == date)
        {
            departure.ArriveAt = TimeOnly.FromDateTime(arriveAt);
        }

        return next;
    }
}
