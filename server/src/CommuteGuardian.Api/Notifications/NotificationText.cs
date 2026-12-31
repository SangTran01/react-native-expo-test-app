using System.Globalization;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Reports;

namespace CommuteGuardian.Api.Notifications;

/// <summary>What a notification says. The advice comes first, because phones cut off the rest.</summary>
public sealed record NotificationText(string Title, string Subtitle, string Body)
{
    private const int MaxBodyLength = 600;

    private const string LeaveEarly = "⚠️ Consider leaving early";

    public static NotificationText ForProblems(Commute commute, List<NotifiedProblem> problems, bool hasStarted) => new(
        hasStarted ? "⚠️ Problem on your route" : LeaveEarly,
        $"{commute.Name} · {(commute.Arrival is { } plan ? $"arrive by {Format(plan.ArriveBy)}" : FormatWindow(commute.LeaveFrom, commute.LeaveUntil))}",
        Describe(commute, problems));

    /// <param name="problems">Known problems. These replace the usual advice, because the TTC rarely says how long they will last.</param>
    public static NotificationText ForReminder(
        Commute commute, LeaveTime leave, List<NotifiedProblem> problems, bool alertsAreCurrent, DateTime localNow)
    {
        var usually = commute.Arrival is null ? "leave at" : "leave by";
        if (problems.Count > 0)
        {
            return new NotificationText(
                LeaveEarly,
                $"{commute.Name} · usually {usually} {Format(commute.LeaveFrom)}",
                Describe(commute, problems));
        }

        var goal = commute.Arrival is not { } plan ? ""
            : leave.ArriveAt is { } arriveAt && TimeOnly.FromDateTime(arriveAt) > plan.ArriveBy ? $" · arriving about {Format(arriveAt)}"
            : $" · arrive by {Format(plan.ArriveBy)}";
        var due = leave.BoardAt is { } boardAt
            ? $"{LineCatalog.GetName(commute.Lines[0])} is due at {Format(boardAt)}. "
            : "";
        return new NotificationText(
            leave.LeaveAt <= localNow.AddMinutes(1) ? "🚶 Leave now" : $"🚶 {char.ToUpperInvariant(usually[0])}{usually[1..]} {Format(leave.LeaveAt)}",
            commute.Name + goal,
            due + DescribeStatus(commute, alertsAreCurrent));
    }

    private static string DescribeStatus(Commute commute, bool alertsAreCurrent)
    {
        if (!alertsAreCurrent)
        {
            return "Couldn’t check for problems.";
        }

        var unwatched = commute.Lines.Where(line => LineCatalog.GetTtcRouteId(line.LineId) is null).Select(LineCatalog.GetName).ToList();
        var noData = $"No live data for {string.Join(" or ", unwatched)}.";
        return unwatched.Count == 0 ? "No problems reported."
            : unwatched.Count == commute.Lines.Count ? noData
            : $"No problems reported on the TTC. {noData}";
    }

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
