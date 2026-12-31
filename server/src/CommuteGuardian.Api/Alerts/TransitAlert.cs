namespace CommuteGuardian.Api.Alerts;

/// <summary>One alert as it appears in a single read of an agency's feed.</summary>
/// <param name="Category">What the agency files it under. The TTC doesn't say.</param>
/// <param name="Trips">Numbers of the trips it is about, or none if it is about whole lines.</param>
public sealed record TransitAlert(
    string SourceId,
    string Header,
    string Description,
    string Effect,
    string Cause,
    IReadOnlyList<string> Routes,
    IReadOnlyList<string> Stops,
    DateTime? ActiveFrom,
    DateTime? ActiveUntil,
    string? Category = null,
    IReadOnlyList<string>? Trips = null);
