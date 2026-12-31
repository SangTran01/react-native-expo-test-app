using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommuteGuardian.Tests;

public sealed class NotificationTests : IDisposable
{
    private const string Token = "ExponentPushToken[phone]";

    private static readonly CommuteRequest ToWork =
        new("To work", [new("ttc-2", "westbound")], [1, 2, 3, 4, 5], "07:45", "08:15");

    private readonly Clock _clock = new();
    private readonly List<JsonElement> _sent = [];
    private readonly ApiFactory _factory;
    private readonly HttpClient _phone;
    private Func<string, HttpResponseMessage> _answer = Accept;

    public NotificationTests()
    {
        _factory = new ApiFactory
        {
            Clock = _clock,
            Expo = request =>
            {
                var body = JsonSerializer.Deserialize<JsonElement>(request.Content!.ReadAsStream());
                var path = request.RequestUri!.AbsolutePath;
                if (path.EndsWith("/send", StringComparison.Ordinal))
                {
                    _sent.Add(body);
                }

                return _answer(path);
            },
        };
        _phone = _factory.CreateDevice(new string('a', 43));
        SetTime("07:20");
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Warns_before_leaving()
    {
        await SetUpAsync();
        await RecordAsync(Delay("a", "Line 2 Bloor-Danforth: Delays westbound at Pape station."));

        await RunAsync(minutesLater: 2);

        var message = Assert.Single(_sent);
        Assert.Equal(Token, message.GetProperty("to").GetString());
        Assert.Equal("⚠️ Consider leaving early", message.GetProperty("title").GetString());
        Assert.Equal("To work · 7:45–8:15 AM", message.GetProperty("subtitle").GetString());
        Assert.Equal("Line 2: Delays westbound at Pape station.", message.GetProperty("body").GetString());
        // From 07:22 to 08:15.
        Assert.Equal(53 * 60, message.GetProperty("ttl").GetInt32());
    }

    [Theory]
    [InlineData("07:14", 0)]
    [InlineData("07:15", 1)]
    [InlineData("08:15", 1)]
    [InlineData("08:16", 0)]
    public async Task Warns_only_around_departure(string time, int expected)
    {
        await SetUpAsync();
        SetTime("06:00");
        await RecordAsync(Delay("a"));

        SetTime(time);
        await RunAsync();

        Assert.Equal(expected, _sent.Count);
    }

    [Fact]
    public async Task Changes_the_title_once_the_departure_window_opens()
    {
        await SetUpAsync();
        SetTime("07:43");
        await RecordAsync(Delay("a"));

        await RunAsync(minutesLater: 2);

        Assert.Equal("⚠️ Problem on your route", _sent[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task Shows_both_halves_of_the_day_when_a_trip_spans_noon()
    {
        await SetUpAsync(ToWork with { LeaveFrom = "11:45", LeaveUntil = "12:15" });
        SetTime("11:30");
        await RecordAsync(Delay("a"));

        await RunAsync(minutesLater: 2);

        Assert.Equal("To work · 11:45 AM–12:15 PM", _sent[0].GetProperty("subtitle").GetString());
    }

    [Fact]
    public async Task Warns_the_evening_before_a_trip_just_after_midnight()
    {
        // The clock is on a Monday, so this is Tuesday's trip.
        await SetUpAsync(ToWork with { Days = [2], LeaveFrom = "00:10", LeaveUntil = "00:30" });
        SetTime("23:50");
        await RecordAsync(Delay("a"));

        await RunAsync(minutesLater: 2);

        Assert.Single(_sent);
    }

    [Theory]
    [InlineData("another day")]
    [InlineData("turned off")]
    [InlineData("no token")]
    [InlineData("other direction")]
    [InlineData("other line")]
    public async Task Stays_silent_when_it_does_not_apply(string reason)
    {
        await SetUpAsync(ToWork with
        {
            Days = reason == "another day" ? [2, 3] : [1],
            Enabled = reason != "turned off",
        });
        if (reason == "no token")
        {
            Assert.Equal(HttpStatusCode.NoContent, (await _phone.DeleteAsync("/api/push-token")).StatusCode);
        }

        await RecordAsync(reason switch
        {
            "other direction" => Delay("a", "Line 2: Delays eastbound at Pape station."),
            "other line" => Delay("a", route: "1"),
            _ => Delay("a"),
        });
        await RunAsync(minutesLater: 2);

        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Waits_to_see_whether_a_problem_lasts()
    {
        await SetUpAsync();
        await RecordAsync(Delay("a"));

        await RunAsync(minutesLater: 1);
        Assert.Empty(_sent);

        await RecordAsync();
        await RunAsync(minutesLater: 1);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Sends_each_problem_once_a_day()
    {
        await SetUpAsync();
        await RecordAsync(Delay("a"));
        await RunAsync(minutesLater: 2);
        await RunAsync(minutesLater: 1);

        // Edited by the TTC, then removed and posted again under a new ID.
        await RecordAsync(Delay("a", "Line 2: Delays westbound at Pape station due to a signal problem."));
        await RunAsync(minutesLater: 2);
        await RecordAsync(Delay("b"));
        await RunAsync(minutesLater: 2);
        Assert.Single(_sent);

        _clock.Now = _clock.Now.AddDays(1);
        await RunAsync();
        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public async Task Sends_again_when_there_is_more_to_say()
    {
        await SetUpAsync();
        await RecordAsync(Delay("a"));
        await RunAsync(minutesLater: 2);

        await RecordAsync(Delay("a", effect: "NoService"));
        await RunAsync(minutesLater: 1);
        Assert.Equal(2, _sent.Count);

        await RecordAsync(Delay("a", effect: "NoService"), Delay("b", "Line 2: Delays westbound at Keele station."));
        await RunAsync(minutesLater: 2);
        Assert.Equal(3, _sent.Count);
        Assert.Equal(2, _sent[2].GetProperty("body").GetString()!.Split('\n').Length);
        // The latest replaces the earlier ones on the phone.
        Assert.Single(_sent.Select(message => message.GetProperty("collapseId").GetString()).Distinct());
    }

    [Fact]
    public async Task Tries_again_if_expo_is_unavailable()
    {
        await SetUpAsync();
        await RecordAsync(Delay("a"));

        _answer = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        await Assert.ThrowsAsync<HttpRequestException>(() => RunAsync(minutesLater: 2));
        _answer = Accept;
        await RunAsync(minutesLater: 1);
        await RunAsync(minutesLater: 1);

        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public async Task One_rejected_message_does_not_stop_the_others()
    {
        await SetUpAsync();
        await SetUpAsync(phone: _factory.CreateDevice(new string('b', 43)), token: "ExponentPushToken[other]");
        await RecordAsync(Delay("a"));

        _answer = _ => _sent.Count == 1 ? new HttpResponseMessage(HttpStatusCode.BadRequest) : Ticket("""{"status":"ok","id":"t2"}""");
        await RunAsync(minutesLater: 2);

        Assert.Equal(2, _sent.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Forgets_a_phone_that_removed_the_app(bool fromReceipt)
    {
        const string gone = """{"status":"error","message":"gone","details":{"error":"DeviceNotRegistered"}}""";
        await SetUpAsync();
        await RecordAsync(Delay("a"));

        _answer = path => path.EndsWith("/getReceipts", StringComparison.Ordinal)
            ? Json("""{"data":{"t1":""" + gone + "}}")
            : Ticket(fromReceipt ? """{"status":"ok","id":"t1"}""" : gone);
        await RunAsync(minutesLater: 2);
        await RunAsync(minutesLater: 15);

        Assert.Equal(0, await QueryAsync(db => db.PushDevices.CountAsync()));
    }

    [Fact]
    public async Task Checks_each_receipt_once()
    {
        await SetUpAsync();
        await RecordAsync(Delay("a"));
        var checks = 0;
        _answer = path =>
        {
            if (!path.EndsWith("/getReceipts", StringComparison.Ordinal))
            {
                return Ticket("""{"status":"ok","id":"t1"}""");
            }

            // The first time, the receipt isn't ready.
            return Json(++checks == 1 ? """{"data":{}}""" : """{"data":{"t1":{"status":"ok"}}}""");
        };

        await RunAsync(minutesLater: 2);
        await RunAsync(minutesLater: 14);
        Assert.Equal(0, checks);
        for (var i = 0; i < 4; i++)
        {
            await RunAsync(minutesLater: 1);
        }

        Assert.Equal(2, checks);
        Assert.Equal(1, await QueryAsync(db => db.PushDevices.CountAsync()));
    }

    [Fact]
    public async Task A_phone_with_a_new_secret_replaces_its_old_registration()
    {
        await SetUpAsync();
        await SetUpAsync(phone: _factory.CreateDevice(new string('b', 43)));
        await RecordAsync(Delay("a"));

        await RunAsync(minutesLater: 2);

        Assert.Single(_sent);
    }

    [Fact]
    public async Task Deleting_a_commute_deletes_its_notifications()
    {
        var commute = await SetUpAsync();
        await RecordAsync(Delay("a"));
        await RunAsync(minutesLater: 2);
        Assert.Equal(1, await QueryAsync(db => db.SentNotifications.CountAsync()));

        await _phone.DeleteAsync($"/api/commutes/{commute.Id}");

        Assert.Equal(0, await QueryAsync(db => db.SentNotifications.CountAsync()));
    }

    [Fact]
    public async Task Sends_a_test_only_to_a_registered_phone()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _phone.PostAsync("/api/push-token/test", null)).StatusCode);

        await SetUpAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _phone.PostAsync("/api/push-token/test", null)).StatusCode);
        Assert.Equal("✅ Notifications are on", Assert.Single(_sent).GetProperty("title").GetString());

        _answer = _ => new HttpResponseMessage(HttpStatusCode.BadGateway);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _phone.PostAsync("/api/push-token/test", null)).StatusCode);
    }

    [Fact]
    public async Task Sends_a_demo_that_leaves_no_trace()
    {
        var commute = await SetUpAsync();
        var path = $"/api/commutes/{commute.Id}/demo";
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.CreateDevice(new string('z', 43)).PostAsync(path, null)).StatusCode);

        var response = await _phone.PostAsync(path, null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var count = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32();
        for (var tries = 0; _sent.Count < count && tries < 100; tries++)
        {
            await Task.Delay(20);
        }

        Assert.Equal(count, _sent.Count);
        Assert.All(_sent, message => Assert.StartsWith("Demo · ", message.GetProperty("subtitle").GetString()));
        Assert.Equal(0, await QueryAsync(db => db.SentNotifications.CountAsync()));
    }

    [Fact]
    public void Tells_a_story_in_the_demo()
    {
        var commute = new Commute
        {
            DeviceHash = "", Name = "To work", Days = [1], LeaveFrom = new(8, 0), LeaveUntil = new(8, 30), Enabled = true, CreatedAt = default,
            Lines = [new() { LineId = "ttc-510" }, new() { LineId = "ttc-2" }],
            Arrival = new() { ArriveBy = new(8, 45), WalkMinutes = 4, RideMinutes = 10, RestMinutes = 20 },
        };
        var now = new DateTime(2027, 1, 11, 14, 0, 30);

        Assert.Equal(
            [
                new("🚶 Leave by 2:10 PM", "Demo · To work · arrive by 2:51 PM", "510 Spadina is due at 2:16 PM. No problems reported."),
                new("🕒 Leave by 2:14 PM instead", "Demo · To work · arrive by 2:51 PM",
                    "510 Spadina is now due at 2:20 PM. Earlier we said to leave by 2:10 PM.\n510 Spadina: Delays due to a signal problem."),
                new("🕒 You may be late", "Demo · To work · arriving about 3:02 PM",
                    "510 Spadina is now due at 2:32 PM.\n510 Spadina: Delays due to a signal problem."),
            ],
            DemoSender.CreateTexts(commute, now));

        commute.Lines.RemoveAt(0);
        Assert.Equal(["🚶 Leave by 2:10 PM", "⚠️ Consider leaving early"], DemoSender.CreateTexts(commute, now).Select(text => text.Title));
    }

    [Fact]
    public async Task Says_whether_notifications_are_on()
    {
        Assert.Equal("""{"enabled":false}""", await _phone.GetStringAsync("/api/push-token"));

        await SetUpAsync();
        Assert.Equal("""{"enabled":true}""", await _phone.GetStringAsync("/api/push-token"));
        Assert.Equal(
            """{"enabled":false}""",
            await _factory.CreateDevice(new string('b', 43)).GetStringAsync("/api/push-token"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("ExponentPushToken[a b]")]
    public async Task Rejects_anything_but_an_expo_token(string? token)
    {
        var response = await _phone.PutAsJsonAsync("/api/push-token", new PushTokenRequest(token));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<CommuteResponse> SetUpAsync(CommuteRequest? commute = null, HttpClient? phone = null, string token = Token)
    {
        phone ??= _phone;
        (await phone.PutAsJsonAsync("/api/push-token", new PushTokenRequest(token))).EnsureSuccessStatusCode();
        var response = await phone.PostAsJsonAsync("/api/commutes", commute ?? ToWork);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CommuteResponse>())!;
    }

    private static TransitAlert Delay(
        string id, string header = "Line 2: Delays westbound at Pape station.", string effect = "SignificantDelays", string route = "2") =>
        new(id, header, "", effect, "UnknownCause", [route], [], null, null);

    private async Task RecordAsync(params TransitAlert[] alerts)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AlertRecorder>().RecordAsync(alerts, _clock.Now.UtcDateTime);
    }

    private async Task RunAsync(int minutesLater = 0)
    {
        _clock.Now = _clock.Now.AddMinutes(minutesLater);
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CommuteNotifier>().RunAsync();
    }

    private async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = _factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    // A Monday in winter, when Toronto is five hours behind UTC.
    private void SetTime(string torontoTime) =>
        _clock.Now = new DateTimeOffset(new DateOnly(2027, 1, 11), TimeOnly.Parse(torontoTime), TimeSpan.FromHours(-5)).ToUniversalTime();

    private static HttpResponseMessage Accept(string path) => path.EndsWith("/getReceipts", StringComparison.Ordinal)
        ? Json("""{"data":{"t1":{"status":"ok"}}}""")
        : Ticket("""{"status":"ok","id":"t1"}""");

    private static HttpResponseMessage Ticket(string ticket) => Json($$"""{"data":{{ticket}}}""");

    private static HttpResponseMessage Json(string body) => new() { Content = new StringContent(body, null, "application/json") };
}
