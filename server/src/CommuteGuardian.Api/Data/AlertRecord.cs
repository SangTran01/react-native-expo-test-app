using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;

namespace CommuteGuardian.Api.Data;

/// <summary>An alert from when it first appeared in the feed until it was removed.</summary>
public sealed class AlertRecord
{
    public int Id { get; init; }

    /// <summary>One of <see cref="Agencies"/>.</summary>
    public string Agency { get; init; } = Agencies.Ttc;

    public required string SourceId { get; init; }

    public string Header { get; private set; } = "";

    public string Description { get; private set; } = "";

    public string Effect { get; private set; } = "";

    public string Cause { get; private set; } = "";

    public List<string> Routes { get; private set; } = [];

    public List<string> Stops { get; private set; } = [];

    /// <summary>Numbers of the trips it is about, or none if it is about whole lines.</summary>
    public List<string> Trips { get; private set; } = [];

    /// <summary>What the agency files it under, if it says.</summary>
    public string? Category { get; private set; }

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
            || Category != alert.Category
            || !Stops.SequenceEqual(alert.Stops)
            || !Trips.SequenceEqual(alert.Trips ?? []);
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
        Trips = [.. alert.Trips ?? []];
        Category = alert.Category;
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
