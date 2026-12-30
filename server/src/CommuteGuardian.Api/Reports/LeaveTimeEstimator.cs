using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Trips;

namespace CommuteGuardian.Api.Reports;

/// <summary>When to leave for one trip. All times are Toronto local time.</summary>
/// <param name="ArriveAt">When the trip should end, if live times are known.</param>
/// <param name="BoardAt">When the first streetcar or bus is due, if live times are known.</param>
public sealed record LeaveTime(DateTime LeaveAt, DateTime? ArriveAt = null, DateTime? BoardAt = null)
{
    public bool IsLive => BoardAt is not null;
}

/// <summary>Works out when to leave, from the timetable and then from live times once they are known.</summary>
public sealed class LeaveTimeEstimator(LiveTripFeed live)
{
    // The TTC predicts streetcars and buses about this far ahead.
    private static readonly TimeSpan LiveHorizon = TimeSpan.FromMinutes(30);

    // In 25 minutes of recorded predictions, about 1 in 8 of the 510s expected in 15 minutes came over 2 minutes early.
    private static readonly TimeSpan WaitAtStop = TimeSpan.FromMinutes(2);

    // Less than the margin the trip was planned with, so that a small delay doesn't mean leaving for an earlier one.
    private static readonly TimeSpan LiveMargin = TimeSpan.FromMinutes(3);

    public async Task<LeaveTime> EstimateAsync(
        Commute commute, DateOnly date, DateTime localNow, CancellationToken cancellationToken)
    {
        var usual = new LeaveTime(date.ToDateTime(commute.LeaveFrom));
        var first = commute.Lines[0];
        if (commute.Arrival is not { } plan
            || LineCatalog.GetTtcRouteId(first.LineId) is not { } routeId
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
        var options = (await live.GetDeparturesAsync(routeId, first.StopIds[0], first.StopIds[^1], cancellationToken))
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
        return options.LastOrDefault(option => option.ArriveAt <= arriveBy - LiveMargin) ?? options.FirstOrDefault() ?? usual;
    }

    private static DateTime ToToronto(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, TorontoTime.Zone);

    private static DateTime ToMinute(DateTime time) => new(time.Ticks - (time.Ticks % TimeSpan.TicksPerMinute), time.Kind);
}
