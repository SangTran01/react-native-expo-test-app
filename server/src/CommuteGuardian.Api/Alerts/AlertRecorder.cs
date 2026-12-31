using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Api.Alerts;

public sealed record RecordResult(int Opened, int Updated, int Cleared);

/// <summary>Compares an agency's feed with what is stored and records what opened, changed or cleared.</summary>
public sealed class AlertRecorder(AppDbContext db)
{
    public async Task<RecordResult> RecordAsync(
        IReadOnlyCollection<TransitAlert> feed, DateTime now, string agency = Agencies.Ttc, CancellationToken cancellationToken = default)
    {
        var open = await db.Alerts
            .Where(alert => alert.Agency == agency && alert.ClearedAt == null)
            .ToDictionaryAsync(alert => alert.SourceId, cancellationToken);
        int opened = 0, updated = 0, cleared = 0;

        // If the feed repeats an ID, the last entry wins.
        foreach (var incoming in feed.GroupBy(alert => alert.SourceId).Select(group => group.Last()))
        {
            if (!open.Remove(incoming.SourceId, out var stored))
            {
                stored = new AlertRecord { Agency = agency, SourceId = incoming.SourceId, FirstSeenAt = now };
                db.Alerts.Add(stored);
                stored.Apply(incoming);
                stored.AddChange(AlertChangeKind.Opened, now);
                opened++;
            }
            else if (stored.Apply(incoming))
            {
                stored.AddChange(AlertChangeKind.Updated, now);
                updated++;
            }

            stored.LastSeenAt = now;
        }

        // Whatever is left was open before and is no longer in the feed.
        foreach (var missing in open.Values)
        {
            missing.ClearedAt = now;
            missing.AddChange(AlertChangeKind.Cleared, now);
            cleared++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new RecordResult(opened, updated, cleared);
    }
}
