using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Notifications;
using CommuteGuardian.Api.Reports;
using Google.Protobuf;
using Microsoft.Extensions.DependencyInjection;
using TransitRealtime;

namespace CommuteGuardian.Tests;

public sealed class LeaveTimeTests : IDisposable
{
    // The timetable says to leave at 8:04, get the 510 at 8:08, and arrive at 8:40.
    private static readonly CommuteRequest ToWork = new(
        "To work",
        [new("ttc-510", "northbound", StopIds: ["100", "150", "200"]), new("ttc-2", "westbound")],
        [1, 2, 3, 4, 5],
        "08:04",
        "08:34",
        Arrival: new("08:45", WalkMinutes: 4, RideMinutes: 10, RestMinutes: 22),
        RemindMinutes: 10);

    private readonly Clock _clock = new();
    private readonly List<JsonElement> _sent = [];
    private readonly ApiFactory _factory;
    private readonly HttpClient _phone;
    private int _reads;

    public LeaveTimeTests()
    {
        _factory = new ApiFactory
        {
            Clock = _clock,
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
        SetTime("07:54");
        SetLiveTimes();
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Keeps_the_plan_with_the_commute()
    {
        var saved = await SaveAsync();
        Assert.Equal((ToWork.Arrival, 10), (saved.Arrival, saved.RemindMinutes));

        var changed = ToWork with { Arrival = ToWork.Arrival! with { ArriveBy = "09:00" }, RemindMinutes = null };
        (await _phone.PutAsJsonAsync($"/api/commutes/{saved.Id}", changed)).EnsureSuccessStatusCode();

        var listed = Assert.Single((await _phone.GetFromJsonAsync<List<CommuteResponse>>("/api/commutes"))!);
        Assert.Equal((changed.Arrival, null), (listed.Arrival, listed.RemindMinutes));

        (await _phone.PutAsJsonAsync($"/api/commutes/{saved.Id}", ToWork with { Arrival = null })).EnsureSuccessStatusCode();
        Assert.Null((await _phone.GetFromJsonAsync<List<CommuteResponse>>("/api/commutes"))![0].Arrival);
    }

    [Theory]
    [InlineData("08:04", 4, 10)]
    [InlineData("soon", 4, 10)]
    [InlineData("08:45", -1, 10)]
    [InlineData("08:45", 4, 0)]
    [InlineData("08:45", 4, 21)]
    public async Task Rejects_a_plan_that_makes_no_sense(string arriveBy, int walk, int remind)
    {
        var response = await _phone.PostAsJsonAsync(
            "/api/commutes", ToWork with { Arrival = new(arriveBy, walk, 10, 22), RemindMinutes = remind });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    // On time: leave in time to be at the stop two minutes early.
    [InlineData("08:00 08:08 08:16", "08:02", "08:40", "08:08")]
    // Two minutes late still leaves enough to spare.
    [InlineData("08:02 08:10 08:18", "08:04", "08:42", "08:10")]
    // Any later doesn't, so take the one before.
    [InlineData("08:03 08:11 08:19", "07:57", "08:35", "08:03")]
    // Without live times, use the timetable.
    [InlineData("", "08:04", null, null)]
    public async Task Finds_the_last_streetcar_that_is_on_time(string due, string leaveAt, string? arriveAt, string? boardAt)
    {
        var commute = await SaveAsync();
        SetLiveTimes(due.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(new LeaveReport(leaveAt, arriveAt, boardAt), await GetLeaveAsync(commute));
    }

    [Theory]
    // Nothing gets there in time, so take the next one.
    [InlineData("07:54", "08:20 08:30", "08:14", "08:52", "08:20", LateReason.Gap)]
    // One that can't be reached any more doesn't count.
    [InlineData("07:54", "07:58 08:20", "08:14", "08:52", "08:20", LateReason.Gap)]
    [InlineData("08:04", "08:20", "08:14", "08:52", "08:20", LateReason.Gap)]
    [InlineData("08:05", "08:20", "08:14", "08:52", "08:20", LateReason.PastUsualTime)]
    public async Task Says_why_it_would_be_late(
        string time, string due, string leaveAt, string arriveAt, string boardAt, LateReason reason)
    {
        var commute = await SaveAsync();
        SetTime(time);
        SetLiveTimes(due.Split(' '));

        Assert.Equal(new LeaveReport(leaveAt, arriveAt, boardAt, new LateReport(reason)), await GetLeaveAsync(commute));
    }

    [Theory]
    // The ride usually takes 10 minutes.
    [InlineData("08:08", "08:26", LateReason.SlowRide, 18)]
    // It would have been late anyway.
    [InlineData("08:20", "08:38", LateReason.Gap, null)]
    public async Task Blames_a_slow_ride_only_if_that_is_the_reason(string boardAt, string alightAt, LateReason reason, int? rideMinutes)
    {
        var commute = await SaveAsync();
        SetFeed(Vehicle("510", ("100", boardAt), ("200", alightAt)));

        Assert.Equal(new LateReport(reason, rideMinutes), (await GetLeaveAsync(commute))!.Late);
    }

    [Theory]
    [InlineData("510", "SignificantDelays", true)]
    [InlineData("510", "Detour", false)]
    [InlineData("510", "NoService", false)]
    [InlineData("2", "SignificantDelays", false)]
    public async Task Says_whether_live_times_allow_for_a_problem(string route, string effect, bool expected)
    {
        var commute = await SaveAsync();
        SetLiveTimes("08:08");
        await RecordAsync(Problem(route, effect));
        _factory.Services.GetRequiredService<PollStatus>().LastSuccessAt = _clock.Now.UtcDateTime;

        Assert.Equal(expected, (await GetLeaveAsync(commute))!.AllowsForProblems);
    }

    [Fact]
    public async Task Updates_the_time_to_leave_once_a_change_lasts()
    {
        await SaveAsync();
        SetTime("07:52");
        SetLiveTimes("08:00", "08:08");
        await RunAsync();
        AssertSent("🚶 Leave by 8:02 AM", "To work · arrive by 8:45 AM", "510 Spadina is due at 8:08 AM. No problems reported.");

        // Running late, but still in time.
        await RunAtAsync("07:53", "08:10");
        Assert.Single(_sent);
        // A blip starts the wait again.
        await RunAtAsync("07:54", "08:08");
        await RunAtAsync("07:55", "08:10");
        Assert.Single(_sent);

        await RunAtAsync("07:56", "08:10");
        AssertLastSent(
            "🕒 Leave by 8:04 AM instead", "To work · arrive by 8:45 AM",
            "510 Spadina is now due at 8:10 AM. Earlier we said to leave by 8:02 AM. The TTC hasn’t given a reason.");

        // Compared with the last time given, and earlier counts too.
        await RunAtAsync("07:57", "08:11");
        await RunAtAsync("07:58", "08:05");
        await RunAtAsync("07:59", "08:05");
        Assert.Equal(3, _sent.Count);
        AssertLastSent(
            "🚶 Leave now", "To work · arrive by 8:45 AM",
            "Catch the 510 Spadina due at 8:05 AM. Earlier we said to leave by 8:04 AM.");
    }

    [Fact]
    public async Task Leaves_people_alone_once_they_should_have_left()
    {
        await SaveAsync();
        SetTime("07:52");
        SetLiveTimes("08:08");
        await RunAsync();

        await RunAtAsync("08:02", "08:20");
        await RunAtAsync("08:03", "08:20");

        Assert.Single(_sent);
    }

    [Fact]
    public async Task Gives_the_live_time_when_the_first_line_is_delayed()
    {
        await SaveAsync();
        SetTime("07:49");
        await RecordAsync(Problem("510"));

        await RunAtAsync("07:52", "08:10");
        AssertSent(
            "⚠️ Leave by 8:04 AM", "To work · arrive by 8:45 AM",
            "510 Spadina is due at 8:10 AM.\n510 Spadina: Delays due to a signal problem.");

        await RunAtAsync("07:53", "08:20");
        await RunAtAsync("07:54", "08:20");
        AssertLastSent(
            "🕒 Leave by 8:14 AM instead", "To work · arriving about 8:52 AM",
            "510 Spadina is now due at 8:20 AM. Earlier we said to leave by 8:04 AM.\n510 Spadina: Delays due to a signal problem.");
    }

    [Fact]
    public async Task Gives_no_new_time_with_a_problem_further_on()
    {
        await SaveAsync();
        SetTime("07:49");
        SetLiveTimes("08:08");
        await RunAsync();
        SetTime("07:52");
        await RunAsync();
        await RecordAsync(Problem("2"));

        await RunAtAsync("07:54", "08:12");
        AssertLastSent("⚠️ Consider leaving early", "To work · arrive by 8:45 AM", "Line 2: Delays due to a signal problem.");
        await RunAtAsync("07:55", "08:12");
        await RunAtAsync("07:56", "08:12");

        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public async Task Uses_the_live_time_for_getting_off()
    {
        var commute = await SaveAsync();
        // Slow traffic: the ride takes 15 minutes, not 10, so only the earlier one is on time.
        SetFeed(Vehicle("510", ("100", "08:00"), ("200", "08:15")), Vehicle("510", ("100", "08:08"), ("200", "08:23")));

        Assert.Equal(new LeaveReport("07:54", "08:37", "08:00"), await GetLeaveAsync(commute));
    }

    [Fact]
    public async Task Allows_for_a_temporary_stop()
    {
        var commute = await SaveAsync();
        SetFeed(Vehicle("510", ("100", "08:08"), ("998", "08:12"), ("200", "08:18")));

        Assert.Equal(new LeaveReport("08:02", "08:40", "08:08"), await GetLeaveAsync(commute));
    }

    [Fact]
    public async Task Leaves_out_vehicles_that_turn_back_early()
    {
        var commute = await SaveAsync(ToWork with
        {
            Lines = [new("ttc-510", "northbound", StopIds: ["100", "150", "160", "200"]), new("ttc-2", "westbound")],
        });
        SetFeed(
            Vehicle("510", ("100", "08:06"), ("150", "08:08")),
            // Only the last stop is missing, as it can be for a station.
            Vehicle("510", ("100", "08:03"), ("150", "08:05"), ("160", "08:07")));

        Assert.Equal([At("08:03").UtcDateTime], (await GetArrivalsAsync(commute))!.Times);
        Assert.Equal("08:03", (await GetLeaveAsync(commute))!.BoardAt);
    }

    [Fact]
    public async Task Keeps_vehicles_whose_later_stops_are_too_far_ahead_to_be_listed()
    {
        var commute = await SaveAsync(ToWork with
        {
            Lines = [new("ttc-510", "northbound", StopIds: ["100", "150", "160", "200"]), new("ttc-2", "westbound")],
        });
        var (ends, goesOn) = (_clock.Now.AddMinutes(24), _clock.Now.AddMinutes(26));
        SetFeed(Vehicle("510", ("100", Toronto(ends))), Vehicle("510", ("100", Toronto(goesOn))));

        Assert.Equal([goesOn.UtcDateTime], (await GetArrivalsAsync(commute))!.Times);

        static string Toronto(DateTimeOffset time) => time.ToOffset(TimeSpan.FromHours(-5)).ToString("HH:mm");
    }

    [Fact]
    public async Task Ignores_vehicles_that_are_no_use()
    {
        var commute = await SaveAsync();
        var cancelled = Vehicle("510", ("100", "08:08"), ("200", "08:18"));
        cancelled.TripUpdate.Trip.ScheduleRelationship = TripDescriptor.Types.ScheduleRelationship.Canceled;
        var skipping = Vehicle("510", ("100", "08:08"), ("200", "08:18"));
        skipping.TripUpdate.StopTimeUpdate[0].ScheduleRelationship =
            TripUpdate.Types.StopTimeUpdate.Types.ScheduleRelationship.Skipped;
        SetFeed(
            cancelled,
            skipping,
            Vehicle("511", ("100", "08:08"), ("200", "08:18")),
            Vehicle("510", ("999", "08:08")),
            // Turns off before the stop to get off at.
            Vehicle("510", ("100", "08:08"), ("150", "08:10"), ("998", "08:12"), ("999", "08:14")));

        Assert.Equal(new LeaveReport("08:04", null, null), await GetLeaveAsync(commute));
    }

    [Theory]
    [InlineData("old")]
    [InlineData("down")]
    [InlineData("broken")]
    public async Task Falls_back_to_the_timetable_when_the_feed_is_no_good(string problem)
    {
        var commute = await SaveAsync();
        SetLiveTimes("08:03");
        var good = _factory.LiveTrips;
        _factory.LiveTrips = problem switch
        {
            "down" => _ => new HttpResponseMessage(HttpStatusCode.BadGateway),
            "broken" => _ => new HttpResponseMessage { Content = new ByteArrayContent([255, 255, 255]) },
            _ => good,
        };
        if (problem == "old")
        {
            _clock.Now = _clock.Now.AddMinutes(4);
        }

        Assert.Equal(new LeaveReport("08:04", null, null), await GetLeaveAsync(commute));
    }

    [Fact]
    public async Task Reads_live_times_only_when_they_can_help()
    {
        var commute = await SaveAsync();
        SetLiveTimes("08:08");

        SetTime("07:33");
        Assert.Null(await GetLeaveAsync(commute));
        Assert.Equal(0, _reads);
        // Too soon to choose one, although the next arrivals are listed.
        SetTime("07:37");
        Assert.Equal(new LeaveReport("08:04", null, null), await GetLeaveAsync(commute));

        _reads = 0;

        SetTime("07:54");
        SetLiveTimes("08:08");
        await GetLeaveAsync(commute);
        await GetLeaveAsync(commute);
        Assert.Equal(1, _reads);
    }

    [Theory]
    // The next three, without one that has gone.
    [InlineData("07:53 07:54 08:01 08:09 08:20", "07:54 08:01 08:09")]
    [InlineData("", "")]
    public async Task Lists_the_next_arrivals_whichever_time_was_chosen(string due, string expected)
    {
        var commute = await SaveAsync(ToWork with { Arrival = null });
        SetLiveTimes(due.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        var arrivals = await GetArrivalsAsync(commute);

        Assert.False(arrivals!.IsTooEarly);
        Assert.All(arrivals.Times, time => Assert.Equal(DateTimeKind.Utc, time.Kind));
        Assert.Equal(
            expected.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(time => At(time).UtcDateTime), arrivals.Times);
    }

    [Theory]
    [InlineData("07:33", true)]
    [InlineData("07:34", false)]
    [InlineData("08:34", false)]
    [InlineData("08:35", true)]
    public async Task Looks_up_arrivals_only_around_the_trip(string time, bool isTooEarly)
    {
        var commute = await SaveAsync(ToWork with { Arrival = null });
        SetTime(time);
        SetLiveTimes("08:50");

        var arrivals = await GetArrivalsAsync(commute);

        Assert.Equal((isTooEarly, isTooEarly ? 0 : 1, isTooEarly ? 0 : 1), (arrivals!.IsTooEarly, arrivals.Times.Count, _reads));
    }

    [Fact]
    public async Task Leaves_out_arrivals_it_cannot_know()
    {
        // The subway, a line with no stop chosen, and one that isn't the TTC's.
        foreach (var line in new CommuteLineDto[]
            { new("ttc-2", "westbound", StopIds: ["100", "200"]), new("ttc-510"), new("go-barrie") })
        {
            Assert.Null(await GetArrivalsAsync(await SaveAsync(ToWork with { Arrival = null, Lines = [line] })));
        }

        Assert.Equal(0, _reads);
    }

    [Fact]
    public async Task Reminds_once_before_leaving()
    {
        await SaveAsync();
        SetLiveTimes("08:00", "08:08", "08:16");

        SetTime("07:51");
        await RunAsync();
        Assert.Empty(_sent);

        SetTime("07:52");
        await RunAsync();
        await RunAsync();

        AssertSent("🚶 Leave by 8:02 AM", "To work · arrive by 8:45 AM", "510 Spadina is due at 8:08 AM. No problems reported.");
    }

    [Fact]
    public async Task Says_so_when_it_is_late_already()
    {
        await SaveAsync();
        SetTime("08:13");
        SetLiveTimes("08:20");

        await RunAsync();

        AssertSent("🚶 Leave now", "To work · arriving about 8:52 AM", "510 Spadina is due at 8:20 AM. No problems reported.");
    }

    [Fact]
    public async Task Mentions_a_problem_instead_of_saying_all_is_well()
    {
        await SaveAsync();
        SetTime("07:50");
        await RecordAsync(new TransitAlert(
            "a", "Line 2: Delays westbound at Pape station.", "", "SignificantDelays", "UnknownCause", ["2"], [], null, null));

        SetTime("07:54");
        await RunAsync();
        // The reminder already told them, so there is no separate warning.
        await RunAsync();

        AssertSent("⚠️ Consider leaving early", "To work · usually leave by 8:04 AM", "Line 2: Delays westbound at Pape station.");
    }

    [Theory]
    // Until arriving at 8:45, although the latest time to leave is 8:34.
    [InlineData("2", 22, "08:40", 1)]
    [InlineData("2", 22, "08:45", 1)]
    [InlineData("2", 22, "08:46", 0)]
    // The 510 is behind them once only the rest of the trip is left, unless they may not have left yet.
    [InlineData("510", 22, "08:34", 1)]
    [InlineData("510", 22, "08:35", 0)]
    [InlineData("510", 5, "08:40", 1)]
    [InlineData("510", 5, "08:41", 0)]
    public async Task Warns_on_the_way_about_lines_still_ahead(string route, int restMinutes, string time, int expected)
    {
        await SaveAsync(ToWork with { RemindMinutes = null, Arrival = ToWork.Arrival! with { RestMinutes = restMinutes } });
        SetTime("07:00");
        await RecordAsync(new TransitAlert(
            "a", $"{route}: Delays due to a signal problem.", "", "SignificantDelays", "UnknownCause", [route], [], null, null));

        SetTime(time);
        await RunAsync();

        Assert.Equal(expected, _sent.Count);
    }

    [Fact]
    public async Task Says_when_to_arrive_in_a_warning_on_the_way()
    {
        await SaveAsync(ToWork with { RemindMinutes = null });
        SetTime("08:36");
        await RecordAsync(new TransitAlert(
            "a", "Line 2: Delays westbound at Pape station.", "", "SignificantDelays", "UnknownCause", ["2"], [], null, null));

        SetTime("08:38");
        await RunAsync();

        AssertSent("⚠️ Problem on your route", "To work · arrive by 8:45 AM", "Line 2: Delays westbound at Pape station.");
        Assert.Equal(7 * 60, _sent[0].GetProperty("ttl").GetInt32());
    }

    [Fact]
    public async Task Does_not_remind_people_who_should_be_on_their_way()
    {
        var commute = await SaveAsync();
        SetTime("08:36");
        SetLiveTimes("08:43");

        await RunAsync();

        Assert.Empty(_sent);
        // The app still says when to leave, in case they haven't.
        Assert.Equal("08:43", (await GetLeaveAsync(commute))!.BoardAt);
    }

    [Fact]
    public async Task Ends_a_short_trip_when_it_should_arrive()
    {
        // The latest time to leave, 8:34, is after that.
        var commute = await SaveAsync(ToWork with { Arrival = new("08:20", WalkMinutes: 4, RideMinutes: 5, RestMinutes: 2) });
        SetLiveTimes("08:30");

        SetTime("08:20");
        Assert.NotNull(await GetLeaveAsync(commute));
        SetTime("08:21");
        Assert.Null(await GetLeaveAsync(commute));
        Assert.True((await GetArrivalsAsync(commute))!.IsTooEarly);
    }

    [Fact]
    public async Task Still_reminds_after_warning_about_a_problem()
    {
        await SaveAsync();
        SetTime("07:36");
        await RecordAsync(new TransitAlert(
            "a", "Line 2: Delays westbound at Pape station.", "", "SignificantDelays", "UnknownCause", ["2"], [], null, null));
        SetTime("07:38");
        await RunAsync();
        Assert.Single(_sent);

        SetTime("07:54");
        await RecordAsync();
        await RunAsync();

        Assert.Equal(2, _sent.Count);
        Assert.Equal("🚶 Leave by 8:04 AM", _sent[1].GetProperty("title").GetString());
    }

    [Fact]
    public async Task Admits_when_it_could_not_check_for_problems()
    {
        await SaveAsync();

        await RunAsync(alertsAreCurrent: false);

        AssertSent("🚶 Leave by 8:04 AM", "To work · arrive by 8:45 AM", "Couldn’t check for problems.");
    }

    [Fact]
    public async Task Reminds_about_a_chosen_time_too()
    {
        await SaveAsync(ToWork with { Arrival = null, Lines = [new("ttc-2"), new("go-barrie")] });

        await RunAsync();

        AssertSent("🚶 Leave at 8:04 AM", "To work", "No problems reported on the TTC. No live data for Barrie GO.");
    }

    [Theory]
    [InlineData("08:14", 1)]
    [InlineData("08:15", 0)]
    public async Task Skips_a_reminder_that_is_far_too_late(string time, int expected)
    {
        await SaveAsync(ToWork with { Arrival = null });
        SetTime(time);

        await RunAsync();

        Assert.Equal(expected, _sent.Count);
    }

    [Theory]
    [InlineData("15:00", 2)]
    [InlineData("08:04", 1)]
    public async Task Reminds_again_only_if_the_trip_moves_to_another_time(string leaveFrom, int expected)
    {
        var commute = await SaveAsync(ToWork with { Arrival = null });
        await RunAsync();
        Assert.Single(_sent);

        var changed = ToWork with { Name = "Errand", Arrival = null, LeaveFrom = leaveFrom, LeaveUntil = "15:30" };
        (await _phone.PutAsJsonAsync($"/api/commutes/{commute.Id}", changed)).EnsureSuccessStatusCode();
        SetTime(leaveFrom == "15:00" ? "14:50" : "07:55");
        await RunAsync();
        await RunAsync();

        Assert.Equal(expected, _sent.Count);
    }

    [Fact]
    public async Task Sends_no_reminder_unless_asked()
    {
        await SaveAsync(ToWork with { RemindMinutes = null });

        await RunAsync();

        Assert.Empty(_sent);
    }

    private static TransitAlert Problem(string route, string effect = "SignificantDelays") => new(
        "a", $"{route}: Delays due to a signal problem.", "", effect, "UnknownCause", [route], [], null, null);

    private async Task RunAtAsync(string time, params string[] due)
    {
        SetTime(time);
        SetLiveTimes(due);
        await RunAsync();
    }

    private void AssertSent(string title, string subtitle, string body)
    {
        Assert.Single(_sent);
        AssertLastSent(title, subtitle, body);
    }

    private void AssertLastSent(string title, string subtitle, string body)
    {
        var message = _sent[^1];
        Assert.Equal(
            (title, subtitle, body),
            (message.GetProperty("title").GetString(), message.GetProperty("subtitle").GetString(), message.GetProperty("body").GetString()));
    }

    private async Task<CommuteResponse> SaveAsync(CommuteRequest? commute = null)
    {
        (await _phone.PutAsJsonAsync("/api/push-token", new PushTokenRequest("ExponentPushToken[phone]"))).EnsureSuccessStatusCode();
        var response = await _phone.PostAsJsonAsync("/api/commutes", commute ?? ToWork);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CommuteResponse>())!;
    }

    private async Task<LeaveReport?> GetLeaveAsync(CommuteResponse commute)
    {
        var report = await _phone.GetFromJsonAsync<JsonElement>($"/api/commutes/{commute.Id}/report");
        return report.GetProperty("leave").Deserialize<LeaveReport>(
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } });
    }

    private async Task<ArrivalsReport?> GetArrivalsAsync(CommuteResponse commute)
    {
        var report = await _phone.GetFromJsonAsync<JsonElement>($"/api/commutes/{commute.Id}/report");
        return report.GetProperty("arrivals").Deserialize<ArrivalsReport>(JsonSerializerOptions.Web);
    }

    private async Task RecordAsync(params TransitAlert[] alerts)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AlertRecorder>().RecordAsync(alerts, _clock.Now.UtcDateTime);
    }

    private async Task RunAsync(bool alertsAreCurrent = true)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CommuteNotifier>().RunAsync(alertsAreCurrent ? null : []);
    }

    /// <summary>Has a 510 reach the first stop at each time. Where it gets off is left out, as it can be in the feed.</summary>
    private void SetLiveTimes(params string[] times) =>
        SetFeed(times.Select(time => Vehicle("510", ("100", time), ("150", time))).ToArray());

    private void SetFeed(params FeedEntity[] vehicles)
    {
        var feed = new FeedMessage
        {
            Header = new FeedHeader { GtfsRealtimeVersion = "2.0", Timestamp = (ulong)_clock.Now.ToUnixTimeSeconds() },
        };
        feed.Entity.AddRange(vehicles);
        var bytes = feed.ToByteArray();
        _factory.LiveTrips = _ =>
        {
            _reads++;
            return new HttpResponseMessage { Content = new ByteArrayContent(bytes) };
        };
    }

    private static FeedEntity Vehicle(string route, params (string Stop, string Time)[] stops)
    {
        var trip = new TripUpdate { Trip = new TripDescriptor { TripId = Guid.NewGuid().ToString(), RouteId = route } };
        trip.StopTimeUpdate.AddRange(stops.Select(stop => new TripUpdate.Types.StopTimeUpdate
        {
            StopId = stop.Stop,
            Arrival = new TripUpdate.Types.StopTimeEvent { Time = At(stop.Time).ToUnixTimeSeconds() },
        }));
        return new FeedEntity { Id = trip.Trip.TripId, TripUpdate = trip };
    }

    private void SetTime(string torontoTime) => _clock.Now = At(torontoTime);

    // A Monday in winter, when Toronto is five hours behind UTC.
    private static DateTimeOffset At(string torontoTime) =>
        new DateTimeOffset(new DateOnly(2027, 1, 11), TimeOnly.Parse(torontoTime), TimeSpan.FromHours(-5)).ToUniversalTime();

    private static HttpResponseMessage Json(string body) => new() { Content = new StringContent(body, null, "application/json") };
}
