using System.Security.Claims;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Go;
using CommuteGuardian.Api.Reports;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Api.Notifications;

/// <param name="MinutesBefore">How long before the usual time to leave it was sent. Negative if after, and null if unknown.</param>
public sealed record NotificationResponse(
    DateTime SentAt,
    string CommuteName,
    string Title,
    string Body,
    bool IsReminder,
    int? MinutesBefore,
    List<ProblemResponse> Problems);

/// <param name="Summary">What the notification said.</param>
/// <param name="Agency">Who runs the line, such as "the TTC".</param>
/// <param name="IsFromLiveTimes">Whether the updates were worked out from live times. If not, they are the agency's own words.</param>
/// <param name="Updates">What has been known since the problem began, oldest first.</param>
/// <param name="ClearedAt">Null while the problem is still going on.</param>
public sealed record ProblemResponse(
    string LineName, string Agency, string Summary, bool IsFromLiveTimes, DateTime StartedAt, DateTime? ClearedAt, List<ProblemUpdate> Updates);

public sealed record ProblemUpdate(DateTime At, string Text);

/// <summary>Lists what the calling device was told, and how each problem turned out.</summary>
public static class NotificationEndpoints
{
    private const int MaxNotifications = 100;

    private static readonly TimeSpan History = TimeSpan.FromDays(30);

    // The TTC sometimes removes an alert and posts it again under a new ID.
    private static readonly TimeSpan MaxRepostGap = TimeSpan.FromMinutes(5);

    public static void MapNotificationEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/notifications", ListAsync).RequireAuthorization();

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var deviceHash = user.GetDeviceHash();
        var since = clock.GetUtcNow().UtcDateTime - History;
        var sent = await db.SentNotifications.AsNoTracking()
            .Where(notification => notification.SentAt >= since)
            .Join(db.Commutes.Where(commute => commute.DeviceHash == deviceHash),
                notification => notification.CommuteId, commute => commute.Id,
                (notification, commute) => new { Notification = notification, Commute = commute })
            .OrderByDescending(item => item.Notification.SentAt)
            .Take(MaxNotifications)
            .ToListAsync(cancellationToken);

        var alerts = await LoadAlertsAsync(db, [.. sent.SelectMany(item => item.Notification.Problems)], cancellationToken);
        return Results.Ok(sent.Select(item => new NotificationResponse(
            item.Notification.SentAt,
            item.Commute.Name,
            // The app shows its own icon in place of the emoji.
            string.Concat(item.Notification.Title.SkipWhile(character => !char.IsLetter(character))),
            item.Notification.Body,
            item.Notification.IsReminder,
            GetMinutesBefore(item.Notification),
            [.. item.Notification.Problems
                .Where(problem => alerts.ContainsKey(problem.AlertId))
                .Select(problem => Describe(problem, item.Commute, alerts))])));
    }

    /// <summary>Loads the alerts behind these problems, and later ones on the same routes that may continue them.</summary>
    private static async Task<Dictionary<int, AlertRecord>> LoadAlertsAsync(
        AppDbContext db, List<NotifiedProblem> problems, CancellationToken cancellationToken)
    {
        if (problems.Count == 0)
        {
            return [];
        }

        var ids = problems.Select(problem => problem.AlertId).Distinct().ToList();
        var firstId = ids.Min();
        var routes = problems.Select(problem => LineCatalog.GetFeedRoute(problem.LineId)?.RouteId).OfType<string>().Distinct().ToList();
        return await db.Alerts.AsNoTracking()
            .Include(alert => alert.Changes)
            // Alerts about cancelled GO trains don't always say which line they are on.
            .Where(alert => ids.Contains(alert.Id) || (alert.Id >= firstId && alert.Routes.Any(route => routes.Contains(route))))
            .ToDictionaryAsync(alert => alert.Id, cancellationToken);
    }

    private static ProblemResponse Describe(NotifiedProblem problem, Commute commute, Dictionary<int, AlertRecord> alerts)
    {
        var posts = new List<AlertRecord> { alerts[problem.AlertId] };
        while (FindRepost(posts[^1], alerts.Values) is { } repost)
        {
            posts.Add(repost);
        }

        var updates = new List<ProblemUpdate>();
        foreach (var change in posts.SelectMany(post => post.Changes.OrderBy(change => change.Id)))
        {
            var text = $"{AlertRules.Summarize(change.Header)}\n{change.Description}".Trim();
            if (change.Kind != AlertChangeKind.Cleared && text != updates.LastOrDefault()?.Text)
            {
                updates.Add(new ProblemUpdate(change.At, text));
            }
        }

        return new ProblemResponse(
            GetLineName(problem.LineId, commute), Agencies.GetName(posts[0].Agency), problem.Summary, GoAlerts.IsFromLiveData(posts[0]),
            posts[0].FirstSeenAt, posts[^1].ClearedAt, updates);
    }

    private static AlertRecord? FindRepost(AlertRecord alert, IEnumerable<AlertRecord> alerts) => alerts
        .Where(other => other.Id > alert.Id
            && other.FirstSeenAt >= alert.ClearedAt
            && other.FirstSeenAt <= alert.ClearedAt + MaxRepostGap
            && other.Agency == alert.Agency
            && other.Header == alert.Header)
        .MinBy(other => other.Id);

    private static string GetLineName(string lineId, Commute commute) =>
        // The commute may have been changed since, and no longer use this line.
        commute.Lines.FirstOrDefault(line => line.LineId == lineId) is { } line ? LineCatalog.GetName(line)
            : LineCatalog.Find(lineId)?.Name ?? (LineCatalog.GetFeedRoute(lineId) is { } route ? $"{route.Agency} {route.RouteId}" : lineId);

    private static int? GetMinutesBefore(SentNotification notification) => notification.LeaveFrom is { } leaveFrom
        ? (int)Math.Round((notification.TravelDate.ToDateTime(leaveFrom) - TorontoTime.FromUtc(notification.SentAt)).TotalMinutes)
        : null;
}
