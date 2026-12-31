using System.Globalization;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Reports;

namespace CommuteGuardian.Api.Notifications;

/// <summary>Which agencies' alerts could be read for a notification.</summary>
/// <param name="Known">Those the server reads at all.</param>
public sealed record Coverage(IReadOnlyCollection<string> Known, IReadOnlyCollection<string> Current)
{
    public bool IsKnown(CommuteLine line) => LineCatalog.GetFeedRoute(line.LineId) is { } route && Known.Contains(route.Agency);

    public bool IsCurrent(CommuteLine line) => LineCatalog.GetFeedRoute(line.LineId) is { } route && Current.Contains(route.Agency);
}

/// <summary>What a notification says. The advice comes first, because phones cut off the rest.</summary>
public sealed record NotificationText(string Title, string Subtitle, string Body)
{
    /// <summary>A trip that ends this much earlier or later is news, such as when it means another GO train.</summary>
    public static readonly TimeSpan MinArrivalChange = TimeSpan.FromMinutes(10);

    private const int MaxBodyLength = 600;

    private const string LeaveEarly = "⚠️ Consider leaving early";

    /// <param name="isOnlyLate">Whether all that is wrong is that the train people planned to catch is late.</param>
    /// <param name="wait">What people are waiting for at the first stop, if they left and that is known.</param>
    public static NotificationText ForProblems(
        Commute commute, List<NotifiedProblem> problems, bool hasStarted, bool isOnlyLate, LeaveTime? wait = null) => new(
        isOnlyLate ? "🕒 Your train is running late"
        : hasStarted ? "⚠️ Problem on your route"
        : LeaveEarly,
        wait is not null ? commute.Name + DescribeGoal(commute, wait)
            : $"{commute.Name} · {(commute.Arrival is { } plan ? $"arrive by {Format(plan.ArriveBy)}" : FormatWindow(commute.LeaveFrom, commute.LeaveUntil))}",
        (wait is null || isOnlyLate ? "" : $"{DescribeWait(commute, wait)}\n") + Describe(commute, problems));

    /// <summary>Tells people at the stop that what they are waiting for comes later, or gets them there at another time.</summary>
    /// <param name="change">How much later the trip should end than they were told. Negative if it is earlier.</param>
    public static NotificationText ForWait(
        Commute commute, LeaveTime wait, TimeSpan change, List<NotifiedProblem> problems, Coverage coverage)
    {
        var first = commute.Lines[0];
        var isLater = change >= MinArrivalChange;
        var isEarlier = change <= -MinArrivalChange;
        var status = problems.Count > 0 ? '\n' + Describe(commute, problems)
            : isEarlier ? ""
            : coverage.IsCurrent(first) ? $" {Capitalize(GetAgencyName(first))} hasn’t given a reason."
            : " Couldn’t check for problems.";
        return new NotificationText(
            isLater ? "🕒 You may be late"
                : isEarlier ? wait.Late is null ? "✅ Back on time" : "🕒 You should arrive sooner"
                : $"🕒 {LineCatalog.GetName(first)} is delayed",
            commute.Name + DescribeGoal(commute, wait),
            DescribeWait(commute, wait) + status);
    }

    private static string DescribeWait(Commute commute, LeaveTime wait)
    {
        var due = $"{LineCatalog.GetName(commute.Lines[0])} is now due at {Format(wait.BoardAt!.Value)}.";
        return wait.Late?.Reason is LateReason.MissedConnection or LateReason.SlowRide ? $"{due} {DescribeLate(commute, wait)}" : due;
    }

    /// <param name="canGiveTime">
    /// Whether the time to leave allows for the known problems. If not, they replace it, because it is rarely known how long they will last.
    /// </param>
    public static NotificationText ForReminder(
        Commute commute, LeaveTime leave, List<NotifiedProblem> problems, bool canGiveTime, Coverage coverage, DateTime localNow)
    {
        var usually = commute.Arrival is null ? "leave at" : "leave by";
        if (!canGiveTime)
        {
            return new NotificationText(
                LeaveEarly,
                $"{commute.Name} · usually {usually} {Format(commute.LeaveFrom)}",
                Describe(commute, problems));
        }

        var due = leave.BoardAt is { } boardAt
            ? $"{LineCatalog.GetName(commute.Lines[0])} is due at {Format(boardAt)}.{(problems.Count > 0 ? '\n' : ' ')}"
            : "";
        if (leave.Late?.Reason == LateReason.MissedConnection)
        {
            due = $"{due.TrimEnd()} {DescribeLate(commute, leave)}{(problems.Count > 0 ? '\n' : ' ')}".TrimStart();
        }

        var icon = problems.Count > 0 ? "⚠️" : "🚶";
        return new NotificationText(
            IsNow(leave, localNow) ? $"{icon} Leave now" : $"{icon} {Capitalize(usually)} {Format(leave.LeaveAt)}",
            commute.Name + DescribeGoal(commute, leave),
            due + (problems.Count > 0 ? Describe(commute, problems) : DescribeStatus(commute, coverage)));
    }

    /// <summary>Changes the time to leave that an earlier notification gave.</summary>
    public static NotificationText ForMove(
        Commute commute, LeaveTime leave, DateTime before, List<NotifiedProblem> problems, Coverage coverage, DateTime localNow)
    {
        var first = commute.Lines[0];
        var name = LineCatalog.GetName(first);
        // An earlier time can mean that it comes sooner, or that people need the one before. Neither is a delay to explain.
        var isEarlier = leave.LeaveAt < before;
        var status = problems.Count > 0 ? '\n' + Describe(commute, problems)
            : !coverage.IsCurrent(first) ? " Couldn’t check for problems."
            : isEarlier || leave.Late?.Reason == LateReason.MissedConnection ? ""
            : $" {Capitalize(GetAgencyName(first))} hasn’t given a reason.";
        var due = leave.BoardAt is not { } boardAt ? ""
            : isEarlier || leave.Late?.Reason == LateReason.MissedConnection ? $"Catch the {name} due at {Format(boardAt)}. "
            : $"{name} is now due at {Format(boardAt)}. ";
        var why = leave.Late?.Reason == LateReason.MissedConnection ? $"{DescribeLate(commute, leave)} " : "";
        return new NotificationText(
            IsNow(leave, localNow) ? "🚶 Leave now" : $"🕒 Leave by {Format(leave.LeaveAt)} instead",
            commute.Name + DescribeGoal(commute, leave),
            $"{due}{why}Earlier we said to leave by {Format(before)}.{status}");
    }

    /// <summary>Says that the trip should now end at another time, although the time to leave is still right.</summary>
    public static NotificationText ForArrival(Commute commute, LeaveTime leave, List<NotifiedProblem> problems)
    {
        var still = $"Still leave by {Format(leave.LeaveAt)}.";
        var body = leave.Late is null ? $"You should be on time after all. {still}" : $"{DescribeLate(commute, leave)} {still}";
        return new NotificationText(
            leave.Late is null ? "✅ Back on time" : "🕒 You may be late",
            commute.Name + DescribeGoal(commute, leave),
            problems.Count > 0 ? $"{body}\n{Describe(commute, problems)}" : body);
    }

    /// <summary>Gives the next time to leave to people who may have missed the last one.</summary>
    public static NotificationText ForMissed(Commute commute, LeaveTime leave, DateTime localNow) => new(
        $"🕒 Not left yet? {(IsNow(leave, localNow) ? "Leave now" : $"Leave by {Format(leave.LeaveAt)}")}",
        commute.Name + DescribeGoal(commute, leave),
        $"{(leave.BoardAt is { } boardAt ? $"Catch the {LineCatalog.GetName(commute.Lines[0])} due at {Format(boardAt)}. " : "")}"
            + $"{(leave.Late?.Reason == LateReason.MissedConnection ? $"{DescribeLate(commute, leave)} " : "")}"
            + "If you’re on your way, tap “I’ve left” in the app.");

    private static bool IsNow(LeaveTime leave, DateTime localNow) => leave.LeaveAt <= localNow.AddMinutes(1);

    private static string DescribeGoal(Commute commute, LeaveTime leave) =>
        commute.Arrival is not { } plan ? ""
        : leave.ArriveAt is { } arriveAt && TimeOnly.FromDateTime(arriveAt) > plan.ArriveBy ? $" · arriving about {Format(arriveAt)}"
        : $" · arrive by {Format(plan.ArriveBy)}";

    /// <summary>Says why a trip would be late, as the app does.</summary>
    private static string DescribeLate(Commute commute, LeaveTime leave)
    {
        var first = LineCatalog.GetName(commute.Lines[0]);
        return leave.Late switch
        {
            { Reason: LateReason.SlowRide } late => $"{first} is slow right now: {late.RideMinutes} min instead of {commute.Arrival!.RideMinutes}.",
            { ConnectionAt: { } next, TightAt: { } tight } late =>
                $"It’s tight for the {FormatTime(tight)} {late.ConnectionLine}, and the next is at {FormatTime(next)}.",
            { ConnectionAt: { } next } late => $"The next {late.ConnectionLine} you can catch is at {FormatTime(next)}.",
            _ when leave.BoardAt is { } boardAt => $"The next {first} you can catch is at {Format(boardAt)}.",
            _ => "",
        };
    }

    /// <summary>Formats a time from a <see cref="LateReport"/>.</summary>
    private static string FormatTime(string time) =>
        Format(TimeOnly.ParseExact(time, CommuteResponse.TimeFormat, CultureInfo.InvariantCulture));

    private static string DescribeStatus(Commute commute, Coverage coverage)
    {
        var watched = commute.Lines.Where(coverage.IsCurrent).ToList();
        var noData = $"No live data for {string.Join(" or ", commute.Lines.Except(watched).Select(LineCatalog.GetName))}.";
        return watched.Count == commute.Lines.Count ? "No problems reported."
            : watched.Count > 0 ? $"No problems reported on {string.Join(" or ", watched.Select(GetAgencyName).Distinct())}. {noData}"
            : commute.Lines.Any(coverage.IsKnown) ? "Couldn’t check for problems."
            : noData;
    }

    private static string GetAgencyName(CommuteLine line) => Agencies.GetName(LineCatalog.GetFeedRoute(line.LineId)!.Agency);

    private static string Capitalize(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Describe(Commute commute, List<NotifiedProblem> problems)
    {
        var body = string.Join('\n', problems.Select(problem =>
            $"{LineCatalog.GetName(commute.Lines.First(line => line.LineId == problem.LineId))}: {problem.Summary}"));
        return body.Length > MaxBodyLength ? body[..(MaxBodyLength - 1)] + "…" : body;
    }

    /// <summary>Formats times as the app does, such as "7:45–8:15 AM".</summary>
    private static string FormatWindow(TimeOnly from, TimeOnly until) =>
        from.Hour < 12 == until.Hour < 12
            ? $"{from.ToString("h:mm", CultureInfo.InvariantCulture)}–{Format(until)}"
            : $"{Format(from)}–{Format(until)}";

    private static string Format(DateTime time) => Format(TimeOnly.FromDateTime(time));

    private static string Format(TimeOnly time) => time.ToString("h:mm tt", CultureInfo.InvariantCulture);
}
