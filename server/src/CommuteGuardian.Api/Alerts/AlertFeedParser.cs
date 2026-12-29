using TransitRealtime;

namespace CommuteGuardian.Api.Alerts;

/// <summary>Converts a GTFS-Realtime message into the app's own alert type.</summary>
public static class AlertFeedParser
{
    public static IReadOnlyList<TransitAlert> Parse(byte[] feed) =>
        FeedMessage.Parser.ParseFrom(feed).Entity
            .Where(entity => entity.Alert is not null && !entity.IsDeleted)
            .Select(entity => ToAlert(entity.Id, entity.Alert))
            .ToList();

    private static TransitAlert ToAlert(string id, Alert alert)
    {
        var periods = Periods(alert);
        return new TransitAlert(
            id,
            EnglishText(alert.HeaderText),
            EnglishText(alert.DescriptionText),
            alert.Effect.ToString(),
            alert.Cause.ToString(),
            DistinctValues(alert.InformedEntity.Select(entity => entity.RouteId)),
            DistinctValues(alert.InformedEntity.Select(entity => entity.StopId)),
            // A missing start or end means the period is open on that side.
            periods.Count == 0 || periods.Any(period => !period.HasStart)
                ? null
                : ToUtc(periods.Min(period => period.Start)),
            periods.Count == 0 || periods.Any(period => !period.HasEnd)
                ? null
                : ToUtc(periods.Max(period => period.End)));
    }

    // GTFS-Realtime is replacing active_period with impact_period. The TTC still sends the old one.
    private static IReadOnlyList<TimeRange> Periods(Alert alert) =>
#pragma warning disable CS0612 // Obsolete
        alert.ImpactPeriod.Count > 0 ? alert.ImpactPeriod : alert.ActivePeriod;
#pragma warning restore CS0612

    private static string EnglishText(TranslatedString? text)
    {
        var translations = text?.Translation;
        var match = translations?.FirstOrDefault(t => t.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase))
            ?? translations?.FirstOrDefault();
        return match?.Text.Trim() ?? "";
    }

    // Sorted so that a feed listing the same routes in a new order isn't seen as a change.
    private static List<string> DistinctValues(IEnumerable<string> values) =>
        values.Where(value => value.Length > 0).Distinct().Order(StringComparer.Ordinal).ToList();

    private static DateTime ToUtc(ulong unixSeconds) =>
        DateTimeOffset.FromUnixTimeSeconds((long)unixSeconds).UtcDateTime;
}
