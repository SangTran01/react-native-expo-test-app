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

        Assert.Equal(["The 8:21 AM train is about 12 minutes late, reaching Union Station GO about 9:16 AM."], report.Lines[0].Problems);
        Assert.Equal((12, null), (report.Lines[0].MinutesLate, report.Lines[1].MinutesLate));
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
    // The 8:20 misses it by a minute, so it is still worth a try.
    [InlineData("08:20 08:30", "", "08:14", "09:40", "08:20", "09:05", "08:35")]
    // None is in time for it, so it is the 9:05. Leave as long before that as planned, and not for the 8:24.
    [InlineData("08:24 08:30", "", "08:27", "09:40", null, "09:05")]
    // It is cancelled, so take the one before.
    [InlineData("07:58 08:04", "1258", "07:52", "08:55", "07:58", null)]
    public async Task Gets_to_the_go_train_in_time(
        string streetcars, string cancelled, string leaveAt, string arriveAt, string? boardAt, string? connectionAt, string? tightAt = null)
    {
        _timetable = "1056 08:20 08:48, 1258 08:35 09:03, 1310 09:05 09:33";
        _exceptions = cancelled.Length > 0 ? [Cancelled(cancelled)] : [];
        SetStreetcars(streetcars);

        var leave = (await GetReportAsync(await SaveAsync(TtcFirst))).Leave!;

        Assert.Equal((leaveAt, arriveAt, boardAt), (leave.LeaveAt, leave.ArriveAt, leave.BoardAt));
        Assert.Equal(
            connectionAt is null ? null : new LateReport(LateReason.MissedConnection, null, "Lakeshore West GO", connectionAt, tightAt), leave.Late);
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
            "🕒 Your train is running late", "To the office · arrive by 9:15 AM", "Lakeshore West GO: The 8:35 AM train is about 10 minutes late, reaching Port Credit GO about 9:13 AM.");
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
        Assert.Equal(("Lakeshore West GO", "GO Transit", true), (problem.LineName, problem.Agency, problem.IsFromLiveTimes));
        Assert.Equal(
            ["Train 1258 to Union Station is about 10 minutes late.", "Train 1258 to Union Station is cancelled."],
            problem.Updates.Select(update => update.Text));
    }

    [Fact]
    public async Task Says_when_a_train_on_its_way_arrives()
    {
        _live = [Train("1310", 0, ("OA", "08:21"), ("UN", "09:04"))];
        var commute = await SaveAsync(GoFirst);

        // It left on time, and lost time after that.
        SetTime("08:40");
        _live = [Train("1310", 360, ("UN", "09:10"))];
        await PollAsync();
        var line = (await GetReportAsync(commute)).Lines[0];
        Assert.Equal(
            ("The 8:21 AM train is about 6 minutes late, reaching Union Station GO about 9:10 AM.", 6),
            (Assert.Single(line.Problems), line.MinutesLate));

        _live = [Train("1310", 1200, ("UN", "09:24"))];
        SetTime("08:41");
        Assert.Null((await GetReportAsync(commute)).Lines[0].MinutesLate);

        // It has arrived, and goes on to other stops.
        _live = [Train("1310", 360, ("XX", "09:20"))];
        SetTime("09:12");
        Assert.Equal(LineStatus.Ok, (await GetReportAsync(commute)).Lines[0].Status);
    }

    [Fact]
    public async Task Waits_for_the_next_train_at_home()
    {
        _timetable = "1258 08:35 09:03, 1310 09:05 09:33";
        var commute = await SaveAsync(TtcFirst);

        // The 9:05 is the next one, and it is too early to know which 510 is the last in time for it.
        SetTime("08:01");
        SetStreetcars("08:24 08:30");
        Assert.Equal(("08:27", null), await GetTimesAsync(commute));

        // At the stop from 8:43 on, there would be less than 3 minutes to spare.
        SetTime("08:21");
        SetStreetcars("08:28 08:38 08:46 08:50");
        Assert.Equal(("08:40", "08:46"), await GetTimesAsync(commute));

        // After the usual time to leave and the latest one, until the trip should be over.
        SetTime("08:36");
        SetStreetcars("08:46 08:50");
        Assert.Equal(("08:40", "08:46"), await GetTimesAsync(commute));
        SetTime("09:16");
        Assert.Null((await GetReportAsync(commute)).Leave);
    }

    [Fact]
    public async Task Tells_people_who_missed_the_train_once_when_to_leave_for_the_next()
    {
        _timetable = "1258 08:35 09:03, 1310 09:05 09:33";
        await SaveAsync(TtcFirst);
        await RunAtAsync("07:58", "08:04 08:14");
        AssertLastSent("🚶 Leave by 8:08 AM", "To the office · arrive by 9:15 AM", "510 Spadina is due at 8:14 AM. No problems reported.");

        await RunAtAsync("08:12", "08:24 08:30");
        Assert.Single(_sent);
        await RunAtAsync("08:13", "08:24 08:30");
        AssertLastSent(
            "🕒 Not left yet? Leave by 8:27 AM", "To the office · arriving about 9:40 AM",
            "The next Lakeshore West GO you can catch is at 9:05 AM. If you’re on your way, tap “I’ve left” in the app.");

        // The new time can still change.
        await RunAtAsync("08:21", "08:28 08:38 08:46");
        await RunAtAsync("08:22", "08:28 08:38 08:46");
        AssertLastSent(
            "🕒 Leave by 8:40 AM instead", "To the office · arriving about 9:40 AM",
            "Catch the 510 Spadina due at 8:46 AM. The next Lakeshore West GO you can catch is at 9:05 AM. Earlier we said to leave by 8:27 AM.");
        Assert.Equal(3, _sent.Count);

        // They have most likely left by now, without saying so.
        await RunAtAsync("08:50", "09:00 09:10");
        await RunAtAsync("08:51", "09:00 09:10");
        Assert.Equal(3, _sent.Count);
    }

    [Fact]
    public async Task Does_not_count_a_time_that_was_replaced_as_missed()
    {
        _timetable = "1258 08:35 09:03, 1310 09:35 10:03";
        await SaveAsync(TtcFirst);
        await RunAtAsync("07:48", "08:04");
        await RunAtAsync("07:52", "08:04 08:14");
        await RunAtAsync("07:53", "08:04 08:14");
        // Sent after 7:58, the first time given.
        await RunAtAsync("08:02", "08:12");
        await RunAtAsync("08:03", "08:12");
        Assert.Equal(3, _sent.Count);

        await RunAtAsync("08:11", "08:30");

        Assert.StartsWith("🕒 Not left yet?", _sent[^1].GetProperty("title").GetString());
        Assert.Equal(4, _sent.Count);
    }

    [Fact]
    public async Task Stops_telling_people_when_to_leave_once_they_left()
    {
        _timetable = "1258 08:35 09:03, 1310 09:05 09:33";
        var commute = await SaveAsync(TtcFirst);
        await RunAtAsync("07:58", "08:04 08:14");
        (await _phone.PutAsJsonAsync($"/api/commutes/{commute.Id}/departure", new DepartureRequest("09:40"))).EnsureSuccessStatusCode();

        await RunAtAsync("08:04", "08:24");
        await RunAtAsync("08:05", "08:24");
        await RunAtAsync("08:15", "08:24");
        Assert.Single(_sent);

        // They may be on the later train, which arrives after the time they chose.
        SetTime("09:18");
        _live = [Train("1310", 420, ("PO", "09:40"))];
        await PollAsync();
        SetTime("09:21");
        await PollAsync();
        await RunAsync();
        AssertLastSent(
            "🕒 Your train is running late", "To the office · arrive by 9:15 AM",
            "Lakeshore West GO: The 9:05 AM train is about 7 minutes late, reaching Port Credit GO about 9:40 AM.");
    }

    [Fact]
    public async Task Tells_people_at_the_stop_that_they_will_miss_the_train()
    {
        _timetable = "1258 08:35 09:03, 1310 09:05 09:33";
        var commute = await SaveAsync(TtcFirst);
        await RunAtAsync("07:58", "08:04 08:14");
        SetTime("08:06");
        (await _phone.PutAsJsonAsync($"/api/commutes/{commute.Id}/departure", new DepartureRequest("09:10"))).EnsureSuccessStatusCode();
        await RunAtAsync("08:06", "a@08:14 b@08:24");
        Assert.Equal(new OnTheWayReport("08:14", "09:10", null), (await GetReportAsync(commute)).OnTheWay);

        await RunAtAsync("08:11", "a@08:26 b@08:30");
        Assert.Single(_sent);
        await RunAtAsync("08:12", "a@08:26 b@08:30");
        AssertLastSent(
            "🕒 You may be late", "To the office · arriving about 9:40 AM",
            "510 Spadina is now due at 8:26 AM. The next Lakeshore West GO you can catch is at 9:05 AM. The TTC hasn’t given a reason.");

        // Told already, so only another change is news.
        await RunAtAsync("08:13", "a@08:27 b@08:30");
        await RunAtAsync("08:14", "a@08:27 b@08:30");
        Assert.Equal(2, _sent.Count);

        await RunAtAsync("08:15", "a@08:16 b@08:30");
        await RunAtAsync("08:16", "a@08:16 b@08:30");
        AssertLastSent("✅ Back on time", "To the office · arrive by 9:15 AM", "510 Spadina is now due at 8:16 AM.");

        // They are on it now, so the next one doesn't matter.
        await RunAtAsync("08:17", "b@08:40");
        await RunAtAsync("08:18", "b@08:40");
        Assert.Equal(3, _sent.Count);
        Assert.Equal(new OnTheWayReport(null, "09:10", null), (await GetReportAsync(commute)).OnTheWay);
    }

    [Fact]
    public async Task Follows_the_first_streetcar_even_if_it_overtakes()
    {
        _timetable = "1258 08:35 09:03, 1310 09:05 09:33";
        var commute = await SaveAsync(TtcFirst);
        await RunAtAsync("07:58", "08:04 08:14");
        SetTime("08:00");
        (await _phone.PutAsJsonAsync($"/api/commutes/{commute.Id}/departure", new DepartureRequest("09:10"))).EnsureSuccessStatusCode();
        await RunAtAsync("08:00", "a@08:04 b@08:12");
        await RunAtAsync("08:02", "a@08:15 b@08:08");
        Assert.Equal("08:08", (await GetReportAsync(commute)).OnTheWay!.BoardAt);

        // Later, but not by enough to matter.
        await RunAtAsync("08:03", "a@08:15 b@08:08");
        Assert.Single(_sent);

        await RunAtAsync("08:04", "a@08:15 b@08:10");
        await RunAtAsync("08:05", "a@08:15 b@08:10");
        AssertLastSent(
            "🕒 510 Spadina is delayed", "To the office · arrive by 9:15 AM",
            "510 Spadina is now due at 8:10 AM. The TTC hasn’t given a reason.");
    }

    [Fact]
    public async Task Gives_the_new_times_with_a_problem_at_the_stop()
    {
        _timetable = "1258 08:35 09:03, 1310 09:05 09:33";
        var commute = await SaveAsync(TtcFirst);
        await RunAtAsync("07:58", "08:04 08:14");
        SetTime("08:06");
        var departure = $"/api/commutes/{commute.Id}/departure";
        // The phone was offline for a while.
        (await _phone.PutAsJsonAsync(departure, new DepartureRequest("09:10", new DateTimeOffset(At("08:02"))))).EnsureSuccessStatusCode();
        await RunAtAsync("08:06", "a@08:08");
        await RecordAsync(Agencies.Ttc, new TransitAlert(
            "a", "510 Spadina: Delays due to a collision.", "", "SignificantDelays", "UnknownCause", ["510"], [], null, null));

        await RunAtAsync("08:08", "a@08:26");

        AssertLastSent(
            "⚠️ Problem on your route", "To the office · arriving about 9:40 AM",
            "510 Spadina is now due at 8:26 AM. The next Lakeshore West GO you can catch is at 9:05 AM.\n510 Spadina: Delays due to a collision.");
        await RunAtAsync("08:09", "a@08:26");
        await RunAtAsync("08:10", "a@08:26");
        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public async Task Goes_on_when_people_take_back_that_they_left()
    {
        _timetable = "1258 08:35 09:03, 1310 09:05 09:33";
        var commute = await SaveAsync(TtcFirst);
        await RunAtAsync("07:58", "08:04 08:14");
        var departure = $"/api/commutes/{commute.Id}/departure";
        (await _phone.PutAsJsonAsync(departure, new DepartureRequest(null))).EnsureSuccessStatusCode();
        (await _phone.DeleteAsync(departure)).EnsureSuccessStatusCode();

        await RunAtAsync("08:15", "08:24 08:30");

        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public async Task Records_a_departure_only_for_the_owner()
    {
        var commute = await SaveAsync(TtcFirst);
        var departure = $"/api/commutes/{commute.Id}/departure";
        var other = _factory.CreateDevice(new string('b', 43));

        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(departure, new DepartureRequest(null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync(departure)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _phone.PutAsJsonAsync(departure, new DepartureRequest("soon"))).StatusCode);
    }

    [Fact]
    public async Task Says_before_the_usual_time_to_wait_for_a_later_train_and_reminds_again()
    {
        _timetable = "1258 08:35 09:03, 1310 09:35 10:03";
        _exceptions = [Cancelled("1258")];
        await SaveAsync(TtcFirst with { Arrival = TtcFirst.Arrival! with { ArriveBy = "09:15" } });

        await RunAtAsync("07:51", "08:04 08:14");
        AssertLastSent(
            "🚶 Leave by 8:57 AM", "To the office · arriving about 10:10 AM",
            "The next Lakeshore West GO you can catch is at 9:35 AM. No problems reported.");
        await RunAtAsync("08:20", "08:30");
        Assert.Single(_sent);

        await RunAtAsync("08:47", "08:55 09:05");
        AssertLastSent(
            "🚶 Leave by 8:57 AM", "To the office · arriving about 10:10 AM",
            "The next Lakeshore West GO you can catch is at 9:35 AM. No problems reported.");
        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public async Task Says_when_only_the_arrival_changes()
    {
        _timetable = "1258 08:35 09:03, 1310 09:05 09:33";
        await SaveAsync(TtcFirst);
        await RunAtAsync("07:58", "08:14");
        Assert.Single(_sent);

        // The same 510 now gets there just too late for the 8:35.
        await RunAtAsync("07:59", "08:14", ride: 15);
        await RunAtAsync("08:00", "08:14", ride: 15);
        AssertLastSent(
            "🕒 You may be late", "To the office · arriving about 9:40 AM",
            "It’s tight for the 8:35 AM Lakeshore West GO, and the next is at 9:05 AM. Still leave by 8:08 AM.");

        await RunAtAsync("08:01", "08:14");
        await RunAtAsync("08:02", "08:14");
        AssertLastSent("✅ Back on time", "To the office · arrive by 9:15 AM", "You should be on time after all. Still leave by 8:08 AM.");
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

    private async Task<(string LeaveAt, string? BoardAt)> GetTimesAsync(CommuteResponse commute)
    {
        var leave = (await GetReportAsync(commute)).Leave!;
        return (leave.LeaveAt, leave.BoardAt);
    }

    private async Task RunAtAsync(string time, string streetcars, int? ride = null)
    {
        SetTime(time);
        SetStreetcars(streetcars, ride);
        await RunAsync();
    }

    /// <param name="times">When each reaches the first stop, with its trip ID in front if that matters, such as "a@08:14".</param>
    /// <param name="ride">How many minutes they take, or null to leave that out, as the feed can.</param>
    private void SetStreetcars(string times, int? ride = null)
    {
        var bytes = Feed(times.Split(' ').Select((item, index) =>
        {
            var (id, time) = item.Split('@') is [var name, var at] ? (name, at) : ($"{index}", item);
            var trip = new TripUpdate { Trip = new TripDescriptor { TripId = id, RouteId = "510" } };
            trip.StopTimeUpdate.AddRange(new[] { "100", "150" }.Select(stop => new TripUpdate.Types.StopTimeUpdate
            {
                StopId = stop,
                Arrival = new TripUpdate.Types.StopTimeEvent { Time = Seconds(time) },
            }));
            if (ride is { } minutes)
            {
                trip.StopTimeUpdate.Add(new TripUpdate.Types.StopTimeUpdate
                {
                    StopId = "200",
                    Arrival = new TripUpdate.Types.StopTimeEvent { Time = Seconds(time) + (minutes * 60) },
                });
            }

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
