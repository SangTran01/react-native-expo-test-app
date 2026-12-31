using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Trips;

namespace CommuteGuardian.Api.Reports;

/// <summary>When to leave for one trip. All times are Toronto local time.</summary>
/// <param name="ArriveAt">When the trip should end, if live times are known.</param>
/// <param name="BoardAt">When the first streetcar or bus is due, if live times are known.</param>
/// <param name="Late">Why the trip would end after the time to arrive by, or null if it wouldn't.</param>
public sealed record LeaveTime(DateTime LeaveAt, DateTime? ArriveAt = null, DateTime? BoardAt = null, LateReport? Late = null)
{
    public bool IsLive => BoardAt is not null;
}

public enum LateReason
{
    /// <summary>The last one that would have been on time has gone.</summary>
    PastUsualTime,

    /// <summary>None comes in time, although it isn't past the usual time to leave.</summary>
    Gap,

    /// <summary>The first ride takes longer than in the timetable, and would otherwise have been on time.</summary>
    SlowRide,
}

/// <param name="RideMinutes">How long the first ride takes now. Set only if that is the reason.</param>
public sealed record LateReport(LateReason Reason, int? RideMinutes = null);

/// <summary>Works out when to leave, from the timetable and then from live times once they are known.</summary>
public sealed class LeaveTimeEstimator(LiveTripFeed live)
{
    // The TTC predicts streetcars and buses about this far ahead.
    private static readonly TimeSpan LiveHorizon = TimeSpan.FromMinutes(30);

    // In 25 minutes of recorded predictions, about 1 in 8 of the 510s expected in 15 minutes came over 2 minutes early.
    private static readonly TimeSpan WaitAtStop = TimeSpan.FromMinutes(2);

    // Less than the margin the trip was planned with, so that a small delay doesn't mean leaving for an earlier one.
    private static readonly TimeSpan LiveMargin = TimeSpan.FromMinutes(3);

    // Smaller differences are within the usual error of the predictions.
    private const int MinSlowMinutes = 5;

    public async Task<LeaveTime> EstimateAsync(
        Commute commute, DateOnly date, DateTime localNow, CancellationToken cancellationToken)
    {
        var usual = new LeaveTime(date.ToDateTime(commute.LeaveFrom));
        var first = commute.Lines[0];
        if (commute.Arrival is not { } plan
            || !LineCatalog.HasLiveTimes(first.LineId)
            || first.StopIds.Count < 2)
        {
            return usual;
        }

        var toStop = TimeSpan.FromMinutes(plan.WalkMinutes);
        if (usual.LeaveAt + toStop > localNow + LiveHorizon)
        {
            return usual;
        }

        // The subway isn't in this feed. Its predictions are less reliable, and trains come often.
        var options = (await live.GetDeparturesAsync(first, cancellationToken))
            .Select(departure =>
            {
                var boardAt = ToToronto(departure.BoardAt);
                var alightAt = departure.AlightAt is { } time ? ToToronto(time) : boardAt.AddMinutes(plan.RideMinutes);
                return new LeaveTime(
                    ToMinute(boardAt - toStop - WaitAtStop), ToMinute(alightAt.AddMinutes(plan.RestMinutes)), ToMinute(boardAt));
            })
            .Where(option => option.LeaveAt >= ToMinute(localNow))
            .ToList();

        // The last one that is still on time, or else the next one.
        var arriveBy = date.ToDateTime(plan.ArriveBy);
        var best = options.LastOrDefault(option => option.ArriveAt <= arriveBy - LiveMargin) ?? options.FirstOrDefault() ?? usual;
        return best.ArriveAt > arriveBy ? best with { Late = Explain(best, plan, usual.LeaveAt, arriveBy, localNow) } : best;
    }

    private static LateReport Explain(LeaveTime late, ArrivalPlan plan, DateTime usualLeaveAt, DateTime arriveBy, DateTime localNow)
    {
        var rideMinutes = (int)(late.ArriveAt!.Value - late.BoardAt!.Value).TotalMinutes - plan.RestMinutes;
        var extraMinutes = rideMinutes - plan.RideMinutes;
        if (extraMinutes >= MinSlowMinutes && late.ArriveAt.Value.AddMinutes(-extraMinutes) <= arriveBy)
        {
            return new LateReport(LateReason.SlowRide, rideMinutes);
        }

        return new LateReport(ToMinute(localNow) > usualLeaveAt ? LateReason.PastUsualTime : LateReason.Gap);
    }

    private static DateTime ToToronto(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, TorontoTime.Zone);

    private static DateTime ToMinute(DateTime time) => new(time.Ticks - (time.Ticks % TimeSpan.TicksPerMinute), time.Kind);
}
