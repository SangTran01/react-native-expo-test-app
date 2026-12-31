using System.Globalization;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Go;
using CommuteGuardian.Api.Trips;

namespace CommuteGuardian.Api.Reports;

/// <summary>When to leave for one trip. All times are Toronto local time.</summary>
/// <param name="ArriveAt">When the trip should end, if live times are known, or which GO train it is for.</param>
/// <param name="BoardAt">When the first streetcar or bus is due, if live times are known.</param>
/// <param name="Late">Why the trip would end after the time to arrive by, or null if it wouldn't.</param>
public sealed record LeaveTime(DateTime LeaveAt, DateTime? ArriveAt = null, DateTime? BoardAt = null, LateReport? Late = null)
{
    /// <summary>Whether it is based on what is running now, and isn't just the usual time.</summary>
    public bool IsCurrent => BoardAt is not null || ArriveAt is not null;

    /// <summary>When people should get off the first line, if live times are known.</summary>
    internal DateTime? AlightAt { get; init; }

    /// <summary>Which vehicle it is for, if live times are known.</summary>
    internal string? TripId { get; init; }
}

public enum LateReason
{
    /// <summary>The last one that would have been on time has gone.</summary>
    PastUsualTime,

    /// <summary>None comes in time, although it isn't past the usual time to leave.</summary>
    Gap,

    /// <summary>The first ride takes longer than in the timetable, and would otherwise have been on time.</summary>
    SlowRide,

    /// <summary>The GO train that people can change to arrives too late.</summary>
    MissedConnection,
}

/// <param name="RideMinutes">How long the first ride takes now. Set only if that is the reason.</param>
/// <param name="ConnectionLine">The later line that is the reason, if it is one.</param>
/// <param name="ConnectionAt">When the next one leaves that people can catch, such as "17:35".</param>
/// <param name="TightAt">When the one before that leaves, if they might still just catch it.</param>
public sealed record LateReport(
    LateReason Reason, int? RideMinutes = null, string? ConnectionLine = null, string? ConnectionAt = null, string? TightAt = null);

/// <summary>Works out when to leave, from the timetable and then from live times once they are known.</summary>
public sealed class LeaveTimeEstimator(DepartureFinder departures, GoTrains goTrains)
{
    /// <summary>
    /// How early to arrive by live times. Less than the margin the trip was planned with, so that a small delay
    /// doesn't mean leaving for an earlier one.
    /// </summary>
    public static readonly TimeSpan LiveMargin = TimeSpan.FromMinutes(3);

    // The TTC predicts streetcars and buses about this far ahead. For GO, the timetable is known before that.
    private static readonly TimeSpan LiveHorizon = TimeSpan.FromMinutes(30);

    // In 25 minutes of recorded predictions, about 1 in 8 of the 510s expected in 15 minutes came over 2 minutes early.
    private static readonly TimeSpan WaitAtStop = TimeSpan.FromMinutes(2);

    // Enough to get on, unless the trip was planned with less.
    private static readonly TimeSpan TransferMargin = TimeSpan.FromMinutes(1);

    // Predictions are often this far out, so a train missed by less could still be caught. Don't tell people to wait for the next.
    private static readonly TimeSpan CloseCall = TimeSpan.FromMinutes(3);

    // Streetcars and buses later than this aren't all known yet, so the last one in time for a train can't be picked.
    private static readonly TimeSpan CompleteFor = TimeSpan.FromMinutes(25);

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
        var hasTimetable = LineCatalog.GetFeedRoute(first.LineId)?.Agency == Agencies.Go;
        if (!hasTimetable && usual.LeaveAt + toStop > localNow + LiveHorizon)
        {
            return usual;
        }

        // The subway isn't in this feed. Its predictions are less reliable, and trains come often.
        var connection = await FindConnectionAsync(commute, plan, date, cancellationToken);
        var options = (await departures.GetAsync(commute, date, cancellationToken))
            .Select(departure => CreateOption(departure, plan, connection))
            .Where(option => option.LeaveAt >= ToMinute(localNow))
            .ToList();

        // The last one that is still on time, or else the next one.
        var arriveBy = date.ToDateTime(plan.ArriveBy);
        var best = options.LastOrDefault(option => option.ArriveAt <= arriveBy - LiveMargin) ?? options.FirstOrDefault() ?? usual;
        if (best.ArriveAt <= arriveBy)
        {
            return best;
        }

        if (connection is not null && WaitForTrain(best, options, connection, plan, usual.LeaveAt, arriveBy, localNow) is { } later)
        {
            return later;
        }

        return best.ArriveAt is null ? best : best with { Late = Explain(best, first, connection, plan, usual.LeaveAt, arriveBy, localNow) };
    }

    /// <summary>Works out when people arrive who left already, with the first vehicle that comes after they get to the stop.</summary>
    /// <param name="tripId">The vehicle they were waiting for before.</param>
    /// <returns>That first vehicle, or null if live times aren't known, and whether the one from before is still to come.</returns>
    public async Task<(LeaveTime? Next, bool IsStillToCome)> EstimateWaitAsync(
        Commute commute, DateOnly date, DateTime leftAt, string? tripId, DateTime localNow, CancellationToken cancellationToken)
    {
        var first = commute.Lines[0];
        if (commute.Arrival is not { } plan || !LineCatalog.HasLiveTimes(first.LineId) || first.StopIds.Count < 2)
        {
            return (null, false);
        }

        // People may walk faster than planned, or say that they left a little later than they did.
        var atStop = leftAt.AddMinutes(plan.WalkMinutes) - WaitAtStop;
        var from = ToMinute(atStop > localNow ? atStop : localNow);
        var connection = await FindConnectionAsync(commute, plan, date, cancellationToken);
        var options = (await departures.GetAsync(commute, date, cancellationToken))
            .Select(departure => CreateOption(departure, plan, connection))
            .Where(option => option.BoardAt >= from)
            .ToList();
        var next = options.FirstOrDefault();
        var arriveBy = date.ToDateTime(plan.ArriveBy);
        if (next?.ArriveAt > arriveBy)
        {
            next = next with { Late = Explain(next, first, connection, plan, usualLeaveAt: DateTime.MaxValue, arriveBy, localNow) };
        }

        return (next, options.Any(option => option.TripId == tripId));
    }

    private static LeaveTime CreateOption(LiveDeparture departure, ArrivalPlan plan, Connection? connection)
    {
        var boardAt = ToToronto(departure.BoardAt);
        var alightAt = departure.AlightAt is { } time ? ToToronto(time) : boardAt.AddMinutes(plan.RideMinutes);
        var arriveAt = connection is null ? alightAt.AddMinutes(plan.RestMinutes) : connection.FindArrival(alightAt);
        var beThereAt = departure.BeThereAt is { } early ? ToToronto(early) : boardAt;
        return new LeaveTime(
            ToMinute(beThereAt - TimeSpan.FromMinutes(plan.WalkMinutes) - WaitAtStop),
            arriveAt is { } arrival ? ToMinute(arrival) : null,
            ToMinute(boardAt))
        {
            AlightAt = alightAt,
            TripId = departure.TripId,
        };
    }

    /// <summary>
    /// Once people will be late anyway, finds the last time to leave for the next train, instead of having them wait for it at
    /// the station. Returns null if the next streetcar or bus is still the one to take.
    /// </summary>
    private static LeaveTime? WaitForTrain(
        LeaveTime next, List<LeaveTime> options, Connection connection, ArrivalPlan plan,
        DateTime usualLeaveAt, DateTime arriveBy, DateTime localNow)
    {
        if (next.AlightAt is null && localNow <= usualLeaveAt)
        {
            return null;
        }

        var toStop = TimeSpan.FromMinutes(plan.WalkMinutes);
        var alightAt = next.AlightAt ?? localNow + toStop + WaitAtStop + TimeSpan.FromMinutes(plan.RideMinutes);
        if (connection.FindTrain(alightAt) is not { } train || connection.FindTightTrain(alightAt) is not null)
        {
            return null;
        }

        var arriveAt = connection.GetArrival(train);
        if (arriveAt <= arriveBy)
        {
            return null;
        }

        var late = new LateReport(LateReason.MissedConnection, null, LineCatalog.GetName(connection.Line), Format(train.BoardAt));
        // As long before the train as in the plan.
        var leaveAt = ToToronto(train.BeThereAt).AddMinutes(-connection.Line.Ride!.BoardAfterMinutes) - LiveMargin;
        var lastBoardAt = connection.GetLatestAlight(train) - TimeSpan.FromMinutes(plan.RideMinutes) - LiveMargin;
        if (leaveAt >= localNow && (options.Count == 0 || lastBoardAt > localNow + CompleteFor))
        {
            return new LeaveTime(ToMinute(leaveAt), ToMinute(arriveAt), BoardAt: null, late);
        }

        return options.LastOrDefault(option => connection.IsInTime(train, option.AlightAt!.Value + LiveMargin)) is { } last
            ? last with { Late = late }
            : null;
    }

    private static LateReport Explain(
        LeaveTime late, CommuteLine first, Connection? connection, ArrivalPlan plan,
        DateTime usualLeaveAt, DateTime arriveBy, DateTime localNow)
    {
        var rideMinutes = (int)(late.AlightAt!.Value - late.BoardAt!.Value).TotalMinutes;
        var extraMinutes = rideMinutes - plan.RideMinutes;
        // Some GO trains skip stops, so one that takes longer isn't slow.
        if (first.Ride is null && extraMinutes >= MinSlowMinutes
            && late.AlightAt.Value.AddMinutes(plan.RestMinutes - extraMinutes) <= arriveBy)
        {
            return new LateReport(LateReason.SlowRide, rideMinutes);
        }

        if (connection?.FindTrain(late.AlightAt.Value) is { } train)
        {
            var tight = connection.FindTightTrain(late.AlightAt.Value);
            return new LateReport(
                LateReason.MissedConnection, null, LineCatalog.GetName(connection.Line), Format(train.BoardAt),
                tight is null ? null : Format(tight.BoardAt));
        }

        return new LateReport(ToMinute(localNow) > usualLeaveAt ? LateReason.PastUsualTime : LateReason.Gap);
    }

    /// <summary>Finds the GO trains to change to. They are too far apart to assume that one comes as soon as people get there.</summary>
    private async Task<Connection?> FindConnectionAsync(
        Commute commute, ArrivalPlan plan, DateOnly date, CancellationToken cancellationToken)
    {
        var line = commute.Lines.Skip(1).FirstOrDefault(line => line.Ride is not null);
        var trains = line is null ? null : await goTrains.GetTrainsAsync(commute, line, date, cancellationToken);
        return trains is { Count: > 0 }
            ? new Connection(line!, trains, TimeSpan.FromMinutes(plan.GetMinutesUntil(line!.Ride!)), TimeSpan.FromMinutes(plan.GetMinutesAfter(line.Ride!)))
            : null;
    }

    /// <param name="Before">From getting off the first line to the stop where people get on this one.</param>
    /// <param name="After">From getting off this line to arriving.</param>
    private sealed record Connection(CommuteLine Line, List<GoTrain> Trains, TimeSpan Before, TimeSpan After)
    {
        public GoTrain? FindTrain(DateTime alightAt)
        {
            var margin = Line.Ride!.WaitMinutes >= TransferMargin.TotalMinutes ? TransferMargin : TimeSpan.Zero;
            return Trains.FirstOrDefault(train => !train.IsCancelled && IsInTime(train, alightAt + margin));
        }

        /// <summary>Finds a train that people should miss, but by so little that they could still catch it.</summary>
        public GoTrain? FindTightTrain(DateTime alightAt)
        {
            var next = FindTrain(alightAt);
            var tight = Trains.FirstOrDefault(train => !train.IsCancelled && train.BoardAt + CloseCall >= TorontoTime.ToUtc(alightAt) + Before);
            return tight == next ? null : tight;
        }

        public bool IsInTime(GoTrain train, DateTime alightAt) => alightAt <= GetLatestAlight(train);

        public DateTime GetLatestAlight(GoTrain train) => ToToronto(train.BeThereAt) - Before;

        public DateTime GetArrival(GoTrain train) => ToToronto(train.AlightAt) + After;

        /// <summary>Returns null if no more trains are known.</summary>
        public DateTime? FindArrival(DateTime alightAt) => FindTrain(alightAt) is { } train ? GetArrival(train) : null;
    }

    private static string Format(DateTime utc) => ToToronto(utc).ToString(CommuteResponse.TimeFormat, CultureInfo.InvariantCulture);

    private static DateTime ToToronto(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, TorontoTime.Zone);

    private static DateTime ToMinute(DateTime time) => new(time.Ticks - (time.Ticks % TimeSpan.TicksPerMinute), time.Kind);
}
