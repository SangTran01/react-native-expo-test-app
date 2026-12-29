using CommuteGuardian.Api.Alerts;
using Google.Protobuf;
using TransitRealtime;

#pragma warning disable CS0612 // The TTC still sends the obsolete active_period.

namespace CommuteGuardian.Tests;

public class AlertFeedParserTests
{
    [Fact]
    public void Reads_text_routes_stops_and_times()
    {
        var alert = new Alert
        {
            Effect = Alert.Types.Effect.SignificantDelays,
            HeaderText = Text(("fr", "Retards"), ("en", " Line 1: delays ")),
            ActivePeriod = { new TimeRange { Start = 1_798_566_014 } },
            InformedEntity =
            {
                new EntitySelector { RouteId = "2" },
                new EntitySelector { RouteId = "1", StopId = "13794" },
                new EntitySelector { RouteId = "1" },
            },
        };

        var parsed = Assert.Single(Parse(new FeedEntity { Id = "a", Alert = alert }));

        Assert.Equal("Line 1: delays", parsed.Header);
        Assert.Equal("", parsed.Description);
        Assert.Equal("SignificantDelays", parsed.Effect);
        Assert.Equal(["1", "2"], parsed.Routes);
        Assert.Equal(["13794"], parsed.Stops);
        Assert.Equal(new DateTime(2026, 12, 29, 17, 40, 14, DateTimeKind.Utc), parsed.ActiveFrom);
        Assert.Null(parsed.ActiveUntil);
    }

    [Fact]
    public void Prefers_impact_period_over_the_obsolete_active_period()
    {
        var alert = new Alert
        {
            ActivePeriod = { new TimeRange { Start = 100, End = 900 } },
            ImpactPeriod = { new TimeRange { Start = 200, End = 300 }, new TimeRange { Start = 400, End = 500 } },
        };

        var parsed = Assert.Single(Parse(new FeedEntity { Id = "a", Alert = alert }));

        Assert.Equal(DateTime.UnixEpoch.AddSeconds(200), parsed.ActiveFrom);
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(500), parsed.ActiveUntil);
    }

    [Fact]
    public void Skips_deleted_alerts_and_other_entities()
    {
        var parsed = Parse(
            new FeedEntity { Id = "deleted", IsDeleted = true, Alert = new Alert() },
            new FeedEntity { Id = "vehicle", Vehicle = new VehiclePosition() });

        Assert.Empty(parsed);
    }

    private static IReadOnlyList<TransitAlert> Parse(params FeedEntity[] entities) =>
        AlertFeedParser.Parse(new FeedMessage
        {
            Header = new FeedHeader { GtfsRealtimeVersion = "2.0" },
            Entity = { entities },
        }.ToByteArray());

    private static TranslatedString Text(params (string Language, string Text)[] translations) => new()
    {
        Translation =
        {
            translations.Select(t => new TranslatedString.Types.Translation { Language = t.Language, Text = t.Text }),
        },
    };
}
