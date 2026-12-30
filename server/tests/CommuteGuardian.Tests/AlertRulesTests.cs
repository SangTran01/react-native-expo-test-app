using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Reports;

namespace CommuteGuardian.Tests;

public class AlertRulesTests
{
    private static readonly DateTime Now = new(2027, 1, 4, 13, 0, 0, DateTimeKind.Utc);

    // Wording taken from real TTC alerts.
    [Theory]
    [InlineData("Line 1 Yonge-University: Delays southbound at Wellesley station while we fix a mechanical problem.", "southbound")]
    [InlineData("510 Spadina: Detour Southbound via College St, Bathurst St and Queen St W.", "southbound")]
    [InlineData("Line 1 Yonge-University: Trains are not stopping northbound at Bloor-Yonge station.", "northbound")]
    [InlineData("Line 2 Bloor-Danforth: No service between Broadview and Woodbine stations.", null)]
    [InlineData("506 Carlton: Detour eastbound and westbound via Queen St E.", null)]
    [InlineData("505 Dundas: Detour via Northbourne Rd.", null)]
    public void Reads_the_direction_from_the_wording(string header, string? expected) =>
        Assert.Equal(expected, AlertRules.GetDirection(header));

    [Theory]
    [InlineData("southbound", true)]
    [InlineData("northbound", false)]
    [InlineData(null, true)]
    public void Matches_the_direction_travelled(string? direction, bool expected) =>
        Assert.Equal(expected, AlertRules.Affects(Alert(), "510", Line(direction), Now));

    [Theory]
    [InlineData("Detour", "2,3", "3,4", true)]
    [InlineData("Detour", "1,2", "3,4", false)]
    [InlineData("NoService", "1,2", "3,4", false)]
    [InlineData("SignificantDelays", "1,2", "3,4", true)]
    [InlineData("NoService", "", "3,4", true)]
    [InlineData("NoService", "1,2", "", true)]
    public void Ignores_closures_on_other_parts_of_the_line(string effect, string alertStops, string lineStops, bool expected) =>
        Assert.Equal(expected, AlertRules.Affects(Alert(effect, stops: Split(alertStops)), "510", Line(stops: Split(lineStops)), Now));

    [Theory]
    [InlineData("NoService", true)]
    [InlineData("SignificantDelays", true)]
    [InlineData("Detour", true)]
    [InlineData("UnknownEffect", true)]
    [InlineData("ModifiedService", false)]
    [InlineData("AccessibilityIssue", false)]
    [InlineData("NoEffect", false)]
    public void Ignores_notices_that_are_not_disruptions(string effect, bool expected) =>
        Assert.Equal(expected, AlertRules.Affects(Alert(effect), "510", Line(), Now));

    [Theory]
    [InlineData(-60, 60, true)]
    [InlineData(-60, null, true)]
    [InlineData(null, null, true)]
    [InlineData(1, 60, false)]
    [InlineData(-60, 0, false)]
    public void Counts_only_while_it_is_active(int? fromMinutes, int? untilMinutes, bool expected) =>
        Assert.Equal(expected, AlertRules.Affects(Alert(from: fromMinutes, until: untilMinutes), "510", Line(), Now));

    [Fact]
    public void Ignores_cleared_alerts_and_other_lines()
    {
        var cleared = Alert();
        cleared.ClearedAt = Now;

        Assert.False(AlertRules.Affects(cleared, "510", Line(), Now));
        Assert.False(AlertRules.Affects(Alert(), "51", Line(), Now));
    }

    [Theory]
    [InlineData("Line 2 Bloor-Danforth: No service at Pape station. Thank you for your patience.", "No service at Pape station.")]
    [InlineData("Line 6 Finch West: No service. Thank you for your patience. Line 6 is owned by Metrolinx.", "No service.")]
    [InlineData("501 Queen: Detour via Gerrard St E.", "Detour via Gerrard St E.")]
    [InlineData("No line name here", "No line name here")]
    public void Shortens_the_wording(string header, string expected) =>
        Assert.Equal(expected, AlertRules.Summarize(header));

    private static AlertRecord Alert(string effect = "Detour", int? from = null, int? until = null, List<string>? stops = null)
    {
        var record = new AlertRecord { SourceId = "a", FirstSeenAt = Now };
        record.Apply(new TransitAlert(
            "a", "510 Spadina: Detour southbound via College St.", "", effect, "UnknownCause", ["510"], stops ?? [], At(from), At(until)));
        return record;
    }

    private static CommuteLine Line(string? direction = null, List<string>? stops = null) =>
        new() { LineId = "ttc-510", Direction = direction, StopIds = stops ?? [] };

    private static List<string> Split(string values) => [.. values.Split(',', StringSplitOptions.RemoveEmptyEntries)];

    private static DateTime? At(int? minutes) => minutes is { } value ? Now.AddMinutes(value) : null;
}
