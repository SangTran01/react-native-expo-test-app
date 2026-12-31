using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Go;
using CommuteGuardian.Api.Notifications;
using CommuteGuardian.Api.Reports;
using Google.Protobuf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransitRealtime;

namespace CommuteGuardian.Tests;

/// <summary>Trips that use GO, alone or together with the TTC.</summary>
public sealed class GoCommuteTests : IDisposable
{
    private static readonly JsonSerializerOptions Options =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    // Leave at 8:01, get the 8:21 from Oakville, reach Union at 9:04, and arrive at 9:20 after a ride on Line 1.
    private static readonly CommuteRequest GoFirst = new(
        "To work",
        [
            new("go-lakeshore-west", From: "Oakville GO", To: "Union Station GO", StopIds: ["OA", "CL", "UN"], Ride: new(20, 0, 43)),
            new("ttc-1", "northbound"),
        ],
        [1, 2, 3, 4, 5], "08:01", "08:31", Arrival: new("09:25", WalkMinutes: 20, RideMinutes: 43, RestMinutes: 16), RemindMinutes: 10);

    // Leave at 8:00, get the 510 at 8:04, be at Union at 8:20 for the 8:35, and arrive at 9:10.
    private static readonly CommuteRequest TtcFirst = new(
        "To the office",
        [
            new("ttc-510", "southbound", StopIds: ["100", "150", "200"]),
            new("go-lakeshore-west", From: "Union Station GO", To: "Port Credit GO", StopIds: ["UN", "PO"], Ride: new(35, 15, 28)),
        ],
        [1, 2, 3, 4, 5], "08:00", "08:30", Arrival: new("09:15", WalkMinutes: 4, RideMinutes: 10, RestMinutes: 56), RemindMinutes: 10);

    private readonly Clock _clock = new();
    private readonly List<JsonElement> _sent = [];
    private readonly List<string> _requests = [];
    private readonly ApiFactory _factory;
    private readonly HttpClient _phone;

    private string _timetable = "";
    private List<TripUpdate> _live = [];
    private List<object> _exceptions = [];
    private bool _refuses;

    public GoCommuteTests()
    {
        _factory = new ApiFactory
        {
            Clock = _clock,
            Go = AnswerAsGo,
            LiveTrips = _ => new HttpResponseMessage { Content = new ByteArrayContent(Feed([])) },
            Expo = request =>
            {
                if (request.RequestUri!.AbsolutePath.EndsWith("/getReceipts", StringComparison.Ordinal))
                {
                    return Json("""{"data":{}}""");
                }

                _sent.Add(JsonSerializer.Deserialize<JsonElement>(request.Content!.ReadAsStream()));
                return Json("""{"data":{"status":"ok","id":"t1"}}""");
            },
        };
        _phone = _factory.CreateDevice(new string('a', 43));
        SetTime("07:51");
        _timetable = "1110 08:09 08:52, 1310 08:21 09:04, 1610 08:37 09:20";
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Lists_the_next_trains_with_and_without_live_times()
    {
        _live = [Train("1110", 600, ("OA", "08:19"), ("UN", "09:02")), Train("1310", 0, ("OA", "08:21"), ("UN", "09:04"))];
        _exceptions = [Cancelled("1310")];

        var report = await GetReportAsync(await SaveAsync(GoFirst));

        Assert.Equal([At("08:19"), At("08:37")], report.Arrivals!.Times);
        Assert.Equal(
            [new(At("08:09"), At("08:19"), false), new(At("08:21"), At("08:21"), true), new(At("08:37"), null, false)],
            report.Arrivals.Trains!);
    }

    [Theory]
    [InlineData("1310", 0, "07:59", "08:21", "09:20")]
    // It is a little late, but could make up the time.
    [InlineData("1310", 120, "07:59", "08:23", "09:22")]
    // Trains that run early still wait for the timetable.
    [InlineData("1310", -120, "07:59", "08:21", "09:18")]
    public async Task Leaves_for_the_last_train_that_is_on_time(string number, int delay, string leaveAt, string boardAt, string arriveAt)
    {
        _live =
        [
            Train(number, delay, ("OA", Shift("08:21", delay)), ("UN", Shift("09:04", delay))),
        ];

        var leave = (await GetReportAsync(await SaveAsync(GoFirst))).Leave!;

        Assert.Equal((leaveAt, boardAt, arriveAt, null), (leave.LeaveAt, leave.BoardAt, leave.ArriveAt, leave.Late));
    }

    [Fact]
    public async Task Takes_an_earlier_train_when_the_usual_one_is_cancelled()
    {
        SetTime("07:46");
        _exceptions = [Cancelled("1310"), Cancelled("1610")];
        var commute = await SaveAsync(GoFirst);
        await PollAsync();

        var report = await GetReportAsync(commute);

        // The 8:37 is cancelled too, but would have been too late anyway.
        Assert.Equal((LineStatus.Problem, "The 8:21 AM train is cancelled."), (report.Lines[0].Status, Assert.Single(report.Lines[0].Problems)));
        Assert.Equal(("07:47", "08:09", true), (report.Leave!.LeaveAt, report.Leave.BoardAt, report.Leave.AllowsForProblems));

        SetTime("07:48");
        await PollAsync();
        await RunAsync();
        AssertLastSent(
            "⚠️ Consider leaving early", "To work · arrive by 9:25 AM", "Lakeshore West GO: The 8:21 AM train is cancelled.", isExact: false);
    }

    [Fact]
    public async Task Says_how_late_the_planned_train_is()
    {
        _live = [Train("1310", 720, ("OA", "08:33"), ("UN", "09:16")), Train("1610", 900, ("OA", "08:52"), ("UN", "09:35"))];
        var commute = await SaveAsync(GoFirst);
        await PollAsync();

        var report = await GetReportAsync(commute);

        Assert.Equal(["The 8:21 AM train is about 12 minutes late."], report.Lines[0].Problems);
        // It could still make up 5 of them.
        Assert.Equal(("08:06", "08:33", true), (report.Leave!.LeaveAt, report.Leave.BoardAt, report.Leave.AllowsForProblems));
        Assert.Equal(LineStatus.Ok, report.Lines[1].Status);
    }

    [Fact]
    public async Task Does_not_mix_up_lines_with_the_same_number()
    {
        var commute = await SaveAsync(GoFirst with
        {
            Lines = [new("ttc-29", Name: "29 Dufferin"), new("other-go-transit-29", Name: "GO Transit 29")],
            Arrival = null,
        });
        await RecordAsync(Agencies.Go, Notice("a", "Route 29: Detour.", "29"));
        await RecordAsync(Agencies.Ttc);
        SetCurrent();

        Assert.Equal([LineStatus.Ok, LineStatus.Problem], (await GetReportAsync(commute)).Lines.Select(line => line.Status));
    }

    [Theory]
    // The 510 at 8:04 leaves 15 minutes to change.
    [InlineData("08:04 08:14", "", "08:08", "09:10", "08:14", null)]
    // Any later misses the 8:35.
    [InlineData("08:04 08:20", "", "07:58", "09:10", "08:04", null)]
    // None is in time for it, so it is the 9:05.
    [InlineData("08:20 08:30", "", "08:14", "09:40", "08:20", "09:05")]
    // It is cancelled, so take the one before.
    [InlineData("07:58 08:04", "1258", "07:52", "08:55", "07:58", null)]
    public async Task Gets_to_the_go_train_in_time(
        string streetcars, string cancelled, string leaveAt, string arriveAt, string boardAt, string? connectionAt)
    {
        _timetable = "1056 08:20 08:48, 1258 08:35 09:03, 1310 09:05 09:33";
        _exceptions = cancelled.Length > 0 ? [Cancelled(cancelled)] : [];
        SetStreetcars(streetcars);

        var leave = (await GetReportAsync(await SaveAsync(TtcFirst))).Leave!;

        Assert.Equal((leaveAt, arriveAt, boardAt), (leave.LeaveAt, leave.ArriveAt, leave.BoardAt));
        Assert.Equal(
            connectionAt is null ? null : new LateReport(LateReason.MissedConnection, null, "Lakeshore West GO", connectionAt), leave.Late);
    }

    [Fact]
    public async Task Does_not_say_to_leave_early_for_a_train_that_is_late()
    {
        _timetable = "1258 08:35 09:03";
        _live = [Train("1258", 600, ("UN", "08:45"), ("PO", "09:13"))];
        var commute = await SaveAsync(TtcFirst with { Lines = [new("ttc-1"), TtcFirst.Lines![1]], RemindMinutes = null });
        await PollAsync();
        SetTime("07:53");
        await PollAsync();
        await RunAsync();

        AssertLastSent(
            "🕒 Your train is running late", "To the office · arrive by 9:15 AM", "Lakeshore West GO: The 8:35 AM train is about 10 minutes late.");
        Assert.True((await GetReportAsync(commute)).Leave!.AllowsForProblems);

        // Getting later isn't news again until it is a lot.
        _live = [Train("1258", 780, ("UN", "08:48"), ("PO", "09:16"))];
        SetTime("07:54");
        await PollAsync();
        await RunAsync();
        Assert.Single(_sent);

        _exceptions = [Cancelled("1258")];
        SetTime("07:55");
        await PollAsync();
        await RunAsync();
        AssertLastSent(
            "⚠️ Consider leaving early", "To the office · arrive by 9:15 AM", "Lakeshore West GO: The 8:35 AM train is cancelled.");

        var history = await _phone.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications");
        var problem = Assert.Single(history![0].Problems);
        Assert.Equal(("Lakeshore West GO", "GO Transit"), (problem.LineName, problem.Agency));
        Assert.Equal(
            ["Train 1258 to Union Station is about 10 minutes late.", "Train 1258 to Union Station is cancelled."],
            problem.Updates.Select(update => update.Text));
    }

    [Fact]
    public async Task Says_what_could_be_checked()
    {
        await SaveAsync(GoFirst with { Arrival = null });
        await RunAsync(Agencies.Ttc);
        AssertLastSent(
            "🚶 Leave at 8:01 AM", "To work", "No problems reported on the TTC. No live data for Lakeshore West GO.");
    }

    [Fact]
    public async Task Has_no_go_data_without_a_key()
    {
        using var factory = new ApiFactory { Clock = _clock };
        var phone = factory.CreateDevice(new string('a', 43));
        var saved = await (await phone.PostAsJsonAsync("/api/commutes", GoFirst)).Content.ReadFromJsonAsync<CommuteResponse>();

        var report = await phone.GetFromJsonAsync<CommuteReport>($"/api/commutes/{saved!.Id}/report", Options);

        Assert.Equal(LineStatus.Unavailable, report!.Lines[0].Status);
        Assert.Null(report.Arrivals);
        Assert.Equal("08:01", report.Leave!.LeaveAt);
        Assert.Equal(JsonValueKind.Null, (await phone.GetFromJsonAsync<JsonElement>("/health")).GetProperty("go").ValueKind);
    }

    [Fact]
    public async Task Copes_when_go_refuses_the_key()
    {
        _refuses = true;

        var report = await GetReportAsync(await SaveAsync(GoFirst));

        Assert.Empty(report.Arrivals!.Times);
        Assert.Equal("08:01", report.Leave!.LeaveAt);
        using var scope = _factory.Services.CreateScope();
        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => scope.ServiceProvider.GetRequiredService<GoClient>().GetServiceAlertsAsync(default));
        Assert.DoesNotContain("test-key", exception.ToString());
    }

    [Fact]
    public async Task Asks_go_for_a_timetable_only_once()
    {
        var commute = await SaveAsync(GoFirst);
        await GetReportAsync(commute);
        await GetReportAsync(commute);

        Assert.Equal("Schedule/Journey/20270111/OA/UN/0700/40", Assert.Single(_requests, path => path.StartsWith("Schedule", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Rejects_a_ride_that_makes_no_sense()
    {
        var request = GoFirst with { Lines = [GoFirst.Lines![0]! with { Ride = new(-1, 0, 43) }] };

        Assert.Equal(HttpStatusCode.BadRequest, (await _phone.PostAsJsonAsync("/api/commutes", request)).StatusCode);
    }

    private HttpResponseMessage AnswerAsGo(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath.Split("/V1/")[1];
        lock (_requests)
        {
            _requests.Add(path);
        }

        Assert.Equal("?key=test-key", request.RequestUri.Query);
        if (_refuses)
        {
            return Json("""{"Metadata":{"ErrorCode":"403","ErrorMessage":"Forbidden"}}""");
        }

        var metadata = new { ErrorCode = "200" };
        return path switch
        {
            "Gtfs.proto/Feed/TripUpdates" => new HttpResponseMessage { Content = new ByteArrayContent(Feed(_live)) },
            "ServiceUpdate/Exceptions/All" => Json(JsonSerializer.Serialize(new { Metadata = metadata, Trip = _exceptions })),
            _ when path.StartsWith("Schedule/Journey/", StringComparison.Ordinal) => Json(JsonSerializer.Serialize(new
            {
                Metadata = metadata,
                SchJourneys = new[] { new { Services = _timetable.Split(", ").Select(Service).Append(OtherLine).Append(WithTransfer) } },
            })),
            _ => throw new InvalidOperationException($"This test doesn't expect {path}."),
        };
    }

    private static object Service(string train)
    {
        var parts = train.Split(' ');
        return new
        {
            StartTime = $"2027-01-11 {parts[1]}:00",
            EndTime = $"2027-01-11 {parts[2]}:00",
            Trips = new { Trip = new[] { new { Number = parts[0], Line = "LW" } } },
        };
    }

    // GO lists buses between the same stops too, and trips with a transfer.
    private static object OtherLine => new
    {
        StartTime = "2027-01-11 08:22:00", EndTime = "2027-01-11 09:05:00", Trips = new { Trip = new[] { new { Number = "18020", Line = "18" } } },
    };

    private static object WithTransfer => new
    {
        StartTime = "2027-01-11 08:23:00", EndTime = "2027-01-11 09:06:00",
        Trips = new { Trip = new[] { new { Number = "1", Line = "LW" }, new { Number = "2", Line = "LW" } } },
    };

    private static object Cancelled(string number) => new { TripNumber = number, TripName = "", IsCancelled = "1", IsOverride = "0", Stop = Array.Empty<object>() };

    private static TripUpdate Train(string number, int delay, params (string Stop, string Time)[] stops)
    {
        var trip = new TripUpdate
        {
            Trip = new TripDescriptor { TripId = $"20270111-LW-{number}", RouteId = "01270427-LW" },
            Vehicle = new VehicleDescriptor { Label = "LW - Union Station" },
        };
        trip.StopTimeUpdate.AddRange(stops.Select(stop => new TripUpdate.Types.StopTimeUpdate
        {
            StopId = stop.Stop,
            Departure = new TripUpdate.Types.StopTimeEvent { Time = Seconds(stop.Time), Delay = delay },
        }));
        return trip;
    }

    private void SetStreetcars(string times)
    {
        var bytes = Feed(times.Split(' ').Select((time, index) =>
        {
            var trip = new TripUpdate { Trip = new TripDescriptor { TripId = $"{index}", RouteId = "510" } };
            trip.StopTimeUpdate.AddRange(new[] { "100", "150" }.Select(stop => new TripUpdate.Types.StopTimeUpdate
            {
                StopId = stop,
                Arrival = new TripUpdate.Types.StopTimeEvent { Time = Seconds(time) },
            }));
            return trip;
        }));
        _factory.LiveTrips = _ => new HttpResponseMessage { Content = new ByteArrayContent(bytes) };
    }

    private byte[] Feed(IEnumerable<TripUpdate> trips)
    {
        var feed = new FeedMessage
        {
            Header = new FeedHeader { GtfsRealtimeVersion = "2.0", Timestamp = (ulong)_clock.Now.ToUnixTimeSeconds() },
        };
        feed.Entity.AddRange(trips.Select(trip => new FeedEntity { Id = trip.Trip.TripId, TripUpdate = trip }));
        return feed.ToByteArray();
    }

    private static TransitAlert Notice(string id, string header, string route) =>
        new(id, header, "", "SignificantDelays", "UnknownCause", [route], [], null, null);

    private async Task<CommuteResponse> SaveAsync(CommuteRequest commute)
    {
        (await _phone.PutAsJsonAsync("/api/push-token", new PushTokenRequest("ExponentPushToken[phone]"))).EnsureSuccessStatusCode();
        var response = await _phone.PostAsJsonAsync("/api/commutes", commute);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CommuteResponse>())!;
    }

    private async Task<CommuteReport> GetReportAsync(CommuteResponse commute)
    {
        SetCurrent();
        return (await _phone.GetFromJsonAsync<CommuteReport>($"/api/commutes/{commute.Id}/report", Options))!;
    }

    private void SetCurrent()
    {
        var status = _factory.Services.GetRequiredService<PollStatus>();
        status.LastSuccessAt = status.Go!.LastSuccessAt = _clock.Now.UtcDateTime;
    }

    /// <summary>Records what the live data says, as the server does every minute.</summary>
    private async Task PollAsync()
    {
        var snapshot = await _factory.Services.GetRequiredService<GoTrains>().GetSnapshotAsync(default);
        await RecordAsync(Agencies.Go, [.. GoAlerts.FromSnapshot(snapshot!, new HashSet<string>(), TorontoTime(_clock.Now))]);
    }

    private async Task RecordAsync(string agency, params TransitAlert[] alerts)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AlertRecorder>().RecordAsync(alerts, _clock.Now.UtcDateTime, agency);
    }

    private async Task RunAsync(params string[] agencies)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CommuteNotifier>().RunAsync(agencies.Length > 0 ? agencies : null);
    }

    private void AssertLastSent(string title, string subtitle, string body, bool isExact = true)
    {
        var message = _sent[^1];
        if (isExact)
        {
            Assert.Equal((title, subtitle), (message.GetProperty("title").GetString(), message.GetProperty("subtitle").GetString()));
            Assert.Equal(body, message.GetProperty("body").GetString());
        }
        else
        {
            Assert.Contains(body, message.GetProperty("body").GetString());
        }
    }

    private void SetTime(string time) => _clock.Now = new DateTimeOffset(At(time));

    private static DateTime TorontoTime(DateTimeOffset time) => time.UtcDateTime.AddHours(-5);

    private static long Seconds(string time) => new DateTimeOffset(At(time)).ToUnixTimeSeconds();

    private static string Shift(string time, int seconds) =>
        TimeOnly.Parse(time, CultureInfo.InvariantCulture).Add(TimeSpan.FromSeconds(seconds)).ToString("HH:mm", CultureInfo.InvariantCulture);

    // A Monday in winter, when Toronto is five hours behind UTC.
    private static DateTime At(string time) =>
        new DateTimeOffset(new DateOnly(2027, 1, 11), TimeOnly.Parse(time, CultureInfo.InvariantCulture), TimeSpan.FromHours(-5)).UtcDateTime;

    private static HttpResponseMessage Json(string body) => new() { Content = new StringContent(body, null, "application/json") };
}
