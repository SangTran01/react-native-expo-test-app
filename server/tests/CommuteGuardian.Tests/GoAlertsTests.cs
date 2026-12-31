using CommuteGuardian.Api.Go;
using TransitRealtime;

namespace CommuteGuardian.Tests;

public sealed class GoAlertsTests
{
    private static readonly DateTime LocalNow = new(2027, 1, 11, 8, 0, 0);

    [Theory]
    [InlineData("Service Disruption", "Train Delay", "Lakeshore West delays", "Trains are delayed by a signal problem.", "SignificantDelays")]
    [InlineData("Service Disruption", "Train Cancellation", "The 8:21 is cancelled", "", "ReducedService")]
    [InlineData("Service Disruption", "Train Service Suspension", "Service suspended", "", "NoService")]
    [InlineData("Service Disruption", "Something new", "Trains held at Union", "", "OtherEffect")]
    // Copied from GO on 2026-12-31. It wasn't about a delay at all.
    [InlineData(
        "Service Disruption", "Train Delay", "Ride into the new year with FREE service and special train service",
        "We’ve added special late-night train service to help you get to and from your celebrations safely.", "Information")]
    [InlineData("Service Disruption", "Information", "Service changes start Jan. 4", "Some trips are cancelled.", "Information")]
    [InlineData("Service Disruption", "Temporary Bus Stop Location", "Temporary stop relocation", "Delays are possible.", "Information")]
    [InlineData("Amenity", "Elevator-Escalator Disruption", "Elevator out of service", "Sorry for the disruption.", "Information")]
    public void Counts_only_notices_that_are_about_a_problem(
        string category, string subCategory, string subject, string body, string effect)
    {
        var alert = GoAlerts.FromMessage(new GoMessage(
            "M1", "2027-01-11 07:45:00", subject, body, category, subCategory, [new("LW ")], [], null));

        Assert.Equal((effect, "M1", $"{category} / {subCategory}"), (alert.Effect, alert.SourceId, alert.Category));
        Assert.Equal(["LW"], alert.Routes);
        Assert.Equal(new DateTime(2027, 1, 11, 12, 45, 0, DateTimeKind.Utc), alert.ActiveFrom);
    }

    [Theory]
    [InlineData("LW", 299, false, null)]
    [InlineData("LW", 300, false, "about 5 minutes late")]
    [InlineData("LW", 899, false, "about 10 minutes late")]
    // One that was reported stays a little longer, so that it doesn't come and go.
    [InlineData("LW", 200, true, "about 5 minutes late")]
    [InlineData("LW", 170, true, null)]
    // Buses are late too often.
    [InlineData("21", 900, false, null)]
    public void Reports_trains_that_are_clearly_late(string route, int delay, bool isOpen, string? expected)
    {
        var openIds = isOpen ? new HashSet<string> { "trip-20270111-1258" } : [];

        var alerts = GoAlerts.FromSnapshot(new GoSnapshot([Trip(route, "1258", delay)], []), openIds, LocalNow).ToList();

        if (expected is null)
        {
            Assert.Empty(alerts);
            return;
        }

        var alert = Assert.Single(alerts);
        Assert.Equal(
            ("trip-20270111-1258", $"Lakeshore West GO: Train 1258 to Union Station is {expected}.", "SignificantDelays"),
            (alert.SourceId, alert.Header, alert.Effect));
        Assert.Equal(["1258"], alert.Trips!);
    }

    [Fact]
    public void Reports_cancelled_trips_and_skipped_stops()
    {
        var snapshot = new GoSnapshot(
            [Trip("LW", "1258", 600), Trip("LW", "1310", 0)],
            [
                new("1258", "", "1", []),
                // The train's equipment, not a trip.
                new("E1806W", "", "1", []),
                new("12050", "Casablanca Blvd. 04:47 - Dundas St. 05:27", "0", [new("00139", "Dundas St.", "1"), new("1", "Other", "0")]),
                // Changed, but nothing is cancelled.
                new("647", "", "0", [new("UN", "Union Station", "0")]),
            ]);

        var alerts = GoAlerts.FromSnapshot(snapshot, new HashSet<string>(), LocalNow).ToList();

        Assert.Equal(
            [
                "Lakeshore West GO: Train 1258 to Union Station is cancelled.",
                "GO Transit: Casablanca Blvd. 04:47 - Dundas St. 05:27 isn’t stopping at Dundas St.",
            ],
            alerts.Select(alert => alert.Header));
        Assert.Equal(["00139"], alerts[1].Stops);
    }

    [Fact]
    public void Counts_trips_after_midnight_with_the_day_before()
    {
        var alerts = GoAlerts.FromSnapshot(
            new GoSnapshot([Trip("LW", "1258", 600)], []), new HashSet<string>(), LocalNow.Date.AddHours(1));

        Assert.Equal("trip-20270110-1258", Assert.Single(alerts).SourceId);
    }

    private static TripUpdate Trip(string route, string number, int delay)
    {
        var trip = new TripUpdate
        {
            Trip = new TripDescriptor { TripId = $"20270111-{route}-{number}", RouteId = $"01270427-{route}" },
            Vehicle = new VehicleDescriptor { Label = $"{route} - Union Station" },
        };
        trip.StopTimeUpdate.Add(new TripUpdate.Types.StopTimeUpdate
        {
            StopId = "OA",
            Departure = new TripUpdate.Types.StopTimeEvent { Time = 1, Delay = delay },
        });
        return trip;
    }
}
