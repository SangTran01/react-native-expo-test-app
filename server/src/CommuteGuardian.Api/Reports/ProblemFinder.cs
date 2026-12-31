using System.Globalization;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Go;

namespace CommuteGuardian.Api.Reports;

/// <summary>Whether the time to leave can already make up for a problem, so that leaving early wouldn't help.</summary>
public enum Allowance
{
    Never,

    /// <summary>Only if live times are known, because the time to leave is worked out from those.</summary>
    WithLiveTimes,

    /// <summary>The train people planned to catch is only late, so there is no need to be there sooner.</summary>
    Always,
}

/// <param name="Summary">What is wrong, in one or two sentences.</param>
/// <param name="Severity">Higher is worse, so that people can be told when a problem gets worse.</param>
public sealed record LineProblem(CommuteLine Line, AlertRecord Alert, string Summary, int Severity, Allowance Allowance)
{
    public bool IsAllowedFor(bool isLive) => Allowance == Allowance.Always || (isLive && Allowance == Allowance.WithLiveTimes);
}

/// <summary>Finds which alerts matter for a commute.</summary>
public sealed class ProblemFinder(GoTrains goTrains)
{
    private const int VeryLateMinutes = 15;

    /// <param name="lines">Those still to be used, from <see cref="Commute.Lines"/>.</param>
    /// <param name="date">The day of the trip, or null if it isn't about to start. Alerts about single trains are left out then.</param>
    public async Task<List<LineProblem>> FindAsync(
        Commute commute, IEnumerable<CommuteLine> lines, IReadOnlyCollection<AlertRecord> alerts, DateOnly? date, DateTime now,
        CancellationToken cancellationToken)
    {
        var problems = new List<LineProblem>();
        foreach (var line in lines)
        {
            if (LineCatalog.GetFeedRoute(line.LineId) is not { } route)
            {
                continue;
            }

            var ofAgency = alerts.Where(alert => alert.Agency == route.Agency).ToList();
            var isFirst = ReferenceEquals(line, commute.Lines[0]);
            // Asked for only if needed, because the timetable has to be downloaded.
            var planned = date is { } day && ofAgency.Any(alert => alert.Trips.Count > 0)
                ? await FindPlannedTrainsAsync(commute, line, day, cancellationToken)
                : null;
            foreach (var alert in ofAgency)
            {
                if (alert.Trips.Count == 0
                    // GO's own notice about a train, for a commute that doesn't say which trains it uses.
                    || (planned is null && date is not null && !IsFromLiveData(alert)))
                {
                    if (AlertRules.Affects(alert, route.RouteId, line, now))
                    {
                        problems.Add(new LineProblem(
                            line, alert, AlertRules.Summarize(alert.Header), AlertRules.GetSeverity(alert),
                            isFirst && AlertRules.IsDelay(alert) ? Allowance.WithLiveTimes : Allowance.Never));
                    }
                }
                else if (planned?.FirstOrDefault(train => alert.Trips.Contains(train.Number)) is { } train
                    && Describe(alert, train, line) is { } problem)
                {
                    problems.Add(problem);
                }
            }
        }

        return problems.DistinctBy(problem => (problem.Line.LineId, problem.Summary)).ToList();
    }

    private static bool IsFromLiveData(AlertRecord alert) => alert.SourceId.StartsWith(GoAlerts.TripPrefix, StringComparison.Ordinal);

    private static LineProblem? Describe(AlertRecord alert, GoTrain train, CommuteLine line)
    {
        if (!IsFromLiveData(alert))
        {
            return alert.Effect == GoAlerts.Information
                ? null
                : new LineProblem(line, alert, AlertRules.Summarize(alert.Header), AlertRules.GetSeverity(alert), Allowance.WithLiveTimes);
        }

        // The alert gives the train's number, but people know it by when it leaves their stop.
        var time = TorontoTime.FromUtc(train.ScheduledAt).ToString("h:mm tt", CultureInfo.InvariantCulture);
        var isTrain = LineCatalog.FindGoTrainLine(LineCatalog.GetFeedRoute(line.LineId)?.RouteId) is not null;
        var name = $"The {time} {(isTrain ? "train" : "bus")}";
        if (AlertRules.IsDelay(alert))
        {
            var minutes = train.IsLive ? train.MinutesLate : 0;
            return new LineProblem(
                line, alert, minutes < 2 ? $"{name} is running late." : $"{name} is about {minutes} minutes late.",
                minutes >= VeryLateMinutes ? 2 : 1, Allowance.Always);
        }

        if (alert.Stops.Count == 0)
        {
            return new LineProblem(line, alert, $"{name} is cancelled.", 3, Allowance.WithLiveTimes);
        }

        var skipped = alert.Stops.Contains(line.StopIds[0]) ? line.From ?? "your stop"
            : alert.Stops.Contains(line.StopIds[^1]) ? line.To ?? "your stop"
            : null;
        return skipped is null
            ? null
            : new LineProblem(line, alert, $"{name} isn’t stopping at {skipped}.", 3, Allowance.WithLiveTimes);
    }

    /// <summary>Returns the train people should be on, or each one they could take if they may leave at different times.</summary>
    private async Task<List<GoTrain>?> FindPlannedTrainsAsync(
        Commute commute, CommuteLine line, DateOnly date, CancellationToken cancellationToken)
    {
        if (line.Ride is not { } ride
            || await goTrains.GetTrainsAsync(commute, line, date, cancellationToken) is not { } trains)
        {
            return null;
        }

        var boardAt = TorontoTime.ToUtc(date.ToDateTime(commute.LeaveFrom)).AddMinutes(ride.BoardAfterMinutes);
        if (commute.Arrival is { } plan)
        {
            var alightBy = TorontoTime.ToUtc(date.ToDateTime(plan.ArriveBy))
                - TimeSpan.FromMinutes(plan.GetMinutesAfter(ride)) - LeaveTimeEstimator.LiveMargin;
            var train = trains.LastOrDefault(train => train.AlightAt - (train.BoardAt - train.ScheduledAt) <= alightBy)
                ?? trains.MinBy(train => (train.ScheduledAt - boardAt).Duration());
            return train is null ? [] : [train];
        }

        var last = boardAt + (commute.LeaveUntil - commute.LeaveFrom);
        var possible = trains.Where(train => train.ScheduledAt >= boardAt && train.ScheduledAt <= last).ToList();
        return possible.Count > 0 ? possible : trains.Where(train => train.ScheduledAt >= boardAt).Take(1).ToList();
    }
}
