using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace CommuteGuardian.Tests;

public sealed class HistoryTests : IDisposable
{
    private const string Delays = "Line 2 Bloor-Danforth: Delays westbound at Pape station. Thank you for your patience.";

    private static readonly CommuteRequest ToWork =
        new("To work", [new("ttc-2", "westbound")], [1, 2, 3, 4, 5], "07:45", "08:15");

    private readonly Clock _clock = new();
    private readonly List<JsonElement> _sent = [];
    private readonly ApiFactory _factory;
    private readonly HttpClient _phone;

    public HistoryTests()
    {
        _factory = new ApiFactory
        {
            Clock = _clock,
            Expo = request =>
            {
                var isReceipt = request.RequestUri!.AbsolutePath.EndsWith("/getReceipts", StringComparison.Ordinal);
                if (!isReceipt)
                {
                    _sent.Add(JsonSerializer.Deserialize<JsonElement>(request.Content!.ReadAsStream()));
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(isReceipt ? """{"data":{}}""" : """{"data":{"status":"ok","id":"t1"}}"""),
                };
            },
        };
        _phone = _factory.CreateDevice(new string('a', 43));
        SetTime("07:19");
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Says_what_was_sent_and_how_it_turned_out()
    {
        await SaveAsync();
        await RecordAsync(Alert("a", Delays));
        await RunAsync("07:21");

        var ongoing = Assert.Single(await ListAsync());
        Assert.Equal(
            ("To work", "Consider leaving early", false, 24),
            (ongoing.CommuteName, ongoing.Title, ongoing.IsReminder, ongoing.MinutesBefore));
        var problem = Assert.Single(ongoing.Problems);
        Assert.Equal(("Line 2", "Delays westbound at Pape station.", null), (problem.LineName, problem.Summary, problem.ClearedAt));

        // The same words again aren't an update, whatever else about the alert changed.
        SetTime("07:30");
        await RecordAsync(Alert("a", Delays) with { Cause = "Accident" });
        SetTime("07:40");
        await RecordAsync(Alert("a", "Line 2 Bloor-Danforth: Delays of up to 10 minutes westbound at Pape station."));
        SetTime("08:00");
        await RecordAsync();

        problem = Assert.Single(Assert.Single(await ListAsync()).Problems);
        Assert.Equal((At("07:19"), At("08:00")), (problem.StartedAt, problem.ClearedAt));
        Assert.Equal(
            [
                new(At("07:19"), "Delays westbound at Pape station."),
                new(At("07:40"), "Delays of up to 10 minutes westbound at Pape station."),
            ],
            problem.Updates);
    }

    [Theory]
    [InlineData("07:27", true)]
    [InlineData("07:40", false)]
    public async Task Follows_a_problem_that_is_posted_again(string postedAgainAt, bool isSame)
    {
        await SaveAsync();
        await RecordAsync(Alert("a", Delays));
        await RunAsync("07:21");
        SetTime("07:25");
        await RecordAsync();
        SetTime(postedAgainAt);
        await RecordAsync(Alert("b", Delays));

        var problem = Assert.Single(Assert.Single(await ListAsync()).Problems);

        Assert.Equal(isSame ? null : At("07:25"), problem.ClearedAt);
        Assert.Single(problem.Updates);
    }

    [Fact]
    public async Task Lists_newest_first_and_keeps_what_was_sent_before_a_change()
    {
        var commute = await SaveAsync(ToWork with { RemindMinutes = 10 });
        await RunAsync("07:35");

        var moved = ToWork with { Name = "Errand", Lines = [new("ttc-1")], LeaveFrom = "09:00", LeaveUntil = "09:30", RemindMinutes = 10 };
        (await _phone.PutAsJsonAsync($"/api/commutes/{commute.Id}", moved)).EnsureSuccessStatusCode();
        await RunAsync("08:50");

        Assert.Equal(
            [("Leave at 9:00 AM", 10), ("Leave at 7:45 AM", 10)],
            (await ListAsync()).Select(item => (item.Title, item.MinutesBefore)));
    }

    [Fact]
    public async Task Names_a_line_that_the_commute_no_longer_uses()
    {
        var commute = await SaveAsync(ToWork with { Lines = [new("ttc-2"), new("ttc-29", Name: "29 Dufferin")] });
        await RecordAsync(Alert("a", Delays), Alert("b", "29 Dufferin: Detour.", "29"));
        await RunAsync("07:21");
        (await _phone.PutAsJsonAsync($"/api/commutes/{commute.Id}", ToWork with { Lines = [new("ttc-1")] })).EnsureSuccessStatusCode();

        Assert.Equal(["Line 2", "TTC 29"], Assert.Single(await ListAsync()).Problems.Select(problem => problem.LineName).Order());
    }

    [Fact]
    public async Task Shows_only_this_device_and_the_last_30_days()
    {
        await SaveAsync(ToWork with { RemindMinutes = 10 });
        await RunAsync("07:35");

        Assert.Empty(await ListAsync(_factory.CreateDevice(new string('b', 43))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateDevice(null).GetAsync("/api/notifications")).StatusCode);

        _clock.Now = _clock.Now.AddDays(30);
        Assert.Single(await ListAsync());
        _clock.Now = _clock.Now.AddMinutes(1);
        Assert.Empty(await ListAsync());
    }

    [Fact]
    public async Task Tells_the_app_which_notification_was_tapped()
    {
        await SaveAsync();
        await RecordAsync(Alert("a", Delays));
        await RunAsync("07:21");

        var data = Assert.Single(_sent).GetProperty("data");

        Assert.True(data.GetProperty("hasProblems").GetBoolean());
        Assert.Equal(Assert.Single(await ListAsync()).SentAt, data.GetProperty("sentAt").GetDateTime());
    }

    private static TransitAlert Alert(string id, string header, string route = "2") =>
        new(id, header, "", "SignificantDelays", "UnknownCause", [route], [], null, null);

    private async Task<CommuteResponse> SaveAsync(CommuteRequest? commute = null)
    {
        (await _phone.PutAsJsonAsync("/api/push-token", new PushTokenRequest("ExponentPushToken[phone]"))).EnsureSuccessStatusCode();
        var response = await _phone.PostAsJsonAsync("/api/commutes", commute ?? ToWork);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CommuteResponse>())!;
    }

    private async Task<List<NotificationResponse>> ListAsync(HttpClient? phone = null) =>
        (await (phone ?? _phone).GetFromJsonAsync<List<NotificationResponse>>("/api/notifications"))!;

    private async Task RecordAsync(params TransitAlert[] alerts)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AlertRecorder>().RecordAsync(alerts, _clock.Now.UtcDateTime);
    }

    private async Task RunAsync(string time)
    {
        SetTime(time);
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CommuteNotifier>().RunAsync();
    }

    private void SetTime(string time) => _clock.Now = new DateTimeOffset(At(time));

    // A Monday in winter, when Toronto is five hours behind UTC.
    private static DateTime At(string time) =>
        new DateTimeOffset(new DateOnly(2027, 1, 11), TimeOnly.Parse(time), TimeSpan.FromHours(-5)).UtcDateTime;
}
