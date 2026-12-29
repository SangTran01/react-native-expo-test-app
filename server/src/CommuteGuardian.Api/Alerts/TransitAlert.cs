namespace CommuteGuardian.Api.Alerts;

/// <summary>One alert as it appears in a single read of an agency's feed.</summary>
public sealed record TransitAlert(
    string SourceId,
    string Header,
    string Description,
    string Effect,
    string Cause,
    IReadOnlyList<string> Routes,
    IReadOnlyList<string> Stops,
    DateTime? ActiveFrom,
    DateTime? ActiveUntil);
