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
    private const int MaxBodyLength = 600;

    private const string LeaveEarly = "⚠️ Consider leaving early";

    /// <param name="isOnlyLate">Whether all that is wrong is that the train people planned to catch is late.</param>
    public static NotificationText ForProblems(Commute commute, List<NotifiedProblem> problems, bool hasStarted, bool isOnlyLate) => new(
        isOnlyLate ? "🕒 Your train is running late"
        : hasStarted ? "⚠️ Problem on your route"
        : LeaveEarly,
        $"{commute.Name} · {(commute.Arrival is { } plan ? $"arrive by {Format(plan.ArriveBy)}" : FormatWindow(commute.LeaveFrom, commute.LeaveUntil))}",
        Describe(commute, problems));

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
        var (name, due) = (LineCatalog.GetName(first), Format(leave.BoardAt!.Value));
        // An earlier time can mean that it comes sooner, or that people need the one before. Neither is a delay to explain.
        var isEarlier = leave.LeaveAt < before;
        var status = problems.Count > 0 ? '\n' + Describe(commute, problems)
            : !coverage.IsCurrent(first) ? " Couldn’t check for problems."
            : isEarlier ? ""
            : $" {Capitalize(GetAgencyName(first))} hasn’t given a reason.";
        return new NotificationText(
            IsNow(leave, localNow) ? "🚶 Leave now" : $"🕒 Leave by {Format(leave.LeaveAt)} instead",
            commute.Name + DescribeGoal(commute, leave),
            $"{(isEarlier ? $"Catch the {name} due at {due}." : $"{name} is now due at {due}.")} Earlier we said to leave by {Format(before)}.{status}");
    }

    private static bool IsNow(LeaveTime leave, DateTime localNow) => leave.LeaveAt <= localNow.AddMinutes(1);

    private static string DescribeGoal(Commute commute, LeaveTime leave) =>
        commute.Arrival is not { } plan ? ""
        : leave.ArriveAt is { } arriveAt && TimeOnly.FromDateTime(arriveAt) > plan.ArriveBy ? $" · arriving about {Format(arriveAt)}"
        : $" · arrive by {Format(plan.ArriveBy)}";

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
