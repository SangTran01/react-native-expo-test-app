using CommuteGuardian.Api.Alerts;

namespace CommuteGuardian.Api.Data;

/// <summary>An alert from when it first appeared in the feed until it was removed.</summary>
public sealed class AlertRecord
{
    public int Id { get; init; }

    public required string SourceId { get; init; }

    public string Header { get; private set; } = "";

    public string Description { get; private set; } = "";

    public string Effect { get; private set; } = "";

    public string Cause { get; private set; } = "";

    public List<string> Routes { get; private set; } = [];

    public List<string> Stops { get; private set; } = [];

    public DateTime? ActiveFrom { get; private set; }

    public DateTime? ActiveUntil { get; private set; }

    public DateTime FirstSeenAt { get; init; }

    public DateTime LastSeenAt { get; set; }

    public DateTime? ClearedAt { get; set; }

    public List<AlertChange> Changes { get; } = [];

    /// <summary>Copies the feed's values and returns whether anything changed.</summary>
    public bool Apply(TransitAlert alert)
    {
        var changed = Header != alert.Header
            || Description != alert.Description
            || Effect != alert.Effect
            || Cause != alert.Cause
            || ActiveFrom != alert.ActiveFrom
            || ActiveUntil != alert.ActiveUntil
            || !Routes.SequenceEqual(alert.Routes)
            || !Stops.SequenceEqual(alert.Stops);
        if (!changed)
        {
            return false;
        }

        Header = alert.Header;
        Description = alert.Description;
        Effect = alert.Effect;
        Cause = alert.Cause;
        ActiveFrom = alert.ActiveFrom;
        ActiveUntil = alert.ActiveUntil;
        Routes = [.. alert.Routes];
        Stops = [.. alert.Stops];
        return true;
    }

    public void AddChange(AlertChangeKind kind, DateTime at) => Changes.Add(new AlertChange
    {
        Kind = kind,
        At = at,
        Header = Header,
        Description = Description,
        Effect = Effect,
    });
}

public enum AlertChangeKind
{
    Opened,
    Updated,
    Cleared,
}

/// <summary>What an alert said at the moment it opened, changed or cleared.</summary>
public sealed class AlertChange
{
    public int Id { get; init; }

    public int AlertRecordId { get; init; }

    public AlertChangeKind Kind { get; init; }

    public DateTime At { get; init; }

    public required string Header { get; init; }

    public required string Description { get; init; }

    public required string Effect { get; init; }
}
