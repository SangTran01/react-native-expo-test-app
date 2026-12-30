using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Reports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommuteGuardian.Tests;

public sealed class CommuteEndpointsTests : IDisposable
{
    private static readonly CommuteRequest ToWork =
        new(" To work ", [new("ttc-510", "northbound"), new("go-milton")], [5, 1, 1], "07:45", "08:15");

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData(null)]
    [InlineData("too-short")]
    public async Task Rejects_a_missing_or_weak_secret(string? secret)
    {
        var response = await CreateClient(secret).GetAsync("/api/commutes");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Saves_changes_and_deletes_a_commute()
    {
        var phone = CreateClient(Secret('a'));

        var created = await CreateAsync(phone, ToWork);
        Assert.Equal("To work", created.Name);
        Assert.Equal(
            [("ttc-510", "northbound", "510 Spadina"), ("go-milton", null, "Milton GO")],
            created.Lines.Select(line => (line.Id, line.Direction, line.Name)));
        Assert.Equal([1, 5], created.Days);
        Assert.Equal(("07:45", "08:15", true), (created.LeaveFrom, created.LeaveUntil, created.Enabled));

        var replaced = await phone.PutAsJsonAsync(
            $"/api/commutes/{created.Id}", ToWork with { Name = "Office", Lines = [new("ttc-2")], Enabled = false });
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        var saved = Assert.Single(await ListAsync(phone));
        Assert.Equal((created.Id, "Office", false), (saved.Id, saved.Name, saved.Enabled));
        Assert.Equal("ttc-2", Assert.Single(saved.Lines).Id);

        Assert.Equal(HttpStatusCode.NoContent, (await phone.DeleteAsync($"/api/commutes/{created.Id}")).StatusCode);
        Assert.Empty(await ListAsync(phone));
    }

    [Fact]
    public async Task Saves_the_stops_and_other_lines_of_a_planned_trip()
    {
        var phone = CreateClient(Secret('a'));
        CommuteLineDto bus = new("ttc-929", "northbound", "929 Dufferin Express", "Queen St", "Dufferin Station", ["1", "2"], ["Bloor St", "Hallam St"]);
        CommuteLineDto miWay = new("other-miway-126", null, "MiWay 126", StopIds: []);

        var created = await CreateAsync(phone, ToWork with { Lines = [bus, miWay] });

        Assert.Equivalent(new[] { bus, miWay }, created.Lines, strict: true);
        Assert.Equivalent(created, Assert.Single(await ListAsync(phone)), strict: true);
        await RecordAsync(Alert("a", "929", "929 Dufferin Express: Detour.", "Detour"));
        Assert.Equal(
            [("929 Dufferin Express", LineStatus.Problem), ("MiWay 126", LineStatus.Unavailable)],
            (await GetReportAsync(phone, created.Id)).Lines.Select(line => (line.Name, line.Status)));
    }

    [Fact]
    public async Task Still_reads_commutes_saved_without_stop_names()
    {
        var phone = CreateClient(Secret('a'));
        await CreateAsync(phone, ToWork);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Database.ExecuteSqlRawAsync("UPDATE Commutes SET Lines = json_remove(Lines, '$[0].Via')"));
        }

        Assert.Null(Assert.Single(await ListAsync(phone)).Lines[0].Via);
    }

    [Fact]
    public async Task One_device_cannot_see_or_change_anothers_commutes()
    {
        var owner = CreateClient(Secret('a'));
        var stranger = CreateClient(Secret('b'));
        var url = $"/api/commutes/{(await CreateAsync(owner, ToWork)).Id}";

        Assert.Empty(await ListAsync(stranger));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutAsJsonAsync(url, ToWork)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"{url}/report")).StatusCode);
        Assert.Single(await ListAsync(owner));
    }

    [Fact]
    public async Task Limits_how_many_commutes_a_device_can_save()
    {
        var phone = CreateClient(Secret('a'));
        for (var i = 0; i < 20; i++)
        {
            await CreateAsync(phone, ToWork);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await phone.PostAsJsonAsync("/api/commutes", ToWork)).StatusCode);
    }

    public static TheoryData<string, CommuteRequest> InvalidRequests => new()
    {
        { "name", ToWork with { Name = "  " } },
        { "name", ToWork with { Name = new string('x', 41) } },
        { "lines", ToWork with { Lines = [] } },
        { "lines", ToWork with { Lines = [new("ttc-3")] } },
        { "lines", ToWork with { Lines = [new("ttc-3000", Name: "Too long")] } },
        { "lines", ToWork with { Lines = [new("ttc-29", "outbound", "29 Dufferin")] } },
        { "lines", ToWork with { Lines = [new("ttc-1", StopIds: ["not a stop"])] } },
        { "lines", ToWork with { Lines = [new("ttc-1", Via: [""])] } },
        { "lines", ToWork with { Lines = [null] } },
        { "lines", ToWork with { Lines = [new("ttc-510", "eastbound")] } },
        { "lines", ToWork with { Lines = [new("ttc-2", "eastbound"), new("ttc-2", "westbound")] } },
        { "days", ToWork with { Days = null } },
        { "days", ToWork with { Days = [0] } },
        { "leaveFrom", ToWork with { LeaveFrom = "7:45 AM" } },
        { "leaveUntil", ToWork with { LeaveUntil = "24:00" } },
        { "leaveUntil", ToWork with { LeaveUntil = "07:45" } },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task Explains_what_is_wrong_with_a_request(string field, CommuteRequest request)
    {
        var response = await CreateClient(Secret('a')).PostAsJsonAsync("/api/commutes", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal([field], problem!.Errors.Keys);
    }

    [Fact]
    public async Task Reports_problems_only_in_the_direction_travelled()
    {
        var phone = CreateClient(Secret('a'));
        var commute = await CreateAsync(phone, ToWork with
        {
            Lines = [new("ttc-510", "northbound"), new("ttc-2", "westbound"), new("go-milton")],
        });
        await RecordAsync(
            Alert("a", "510", "510 Spadina: Detour southbound via College St due to a blocked track.", "Detour"),
            Alert("b", "2", "Line 2 Bloor-Danforth: Delays westbound at Chester station. Thank you for your patience.", "SignificantDelays"));

        var report = await GetReportAsync(phone, commute.Id);

        Assert.NotNull(report.CheckedAt);
        Assert.Equal([LineStatus.Ok, LineStatus.Problem, LineStatus.Unavailable], report.Lines.Select(line => line.Status));
        Assert.Equal(["Delays westbound at Chester station."], report.Lines[1].Problems);
    }

    [Fact]
    public async Task Never_reports_ok_from_old_data()
    {
        var phone = CreateClient(Secret('a'));
        var commute = await CreateAsync(phone, ToWork with { Lines = [new("ttc-1")] });

        Assert.Equal(LineStatus.Unavailable, (await GetReportAsync(phone, commute.Id)).Lines[0].Status);

        await RecordAsync();
        Assert.Equal(LineStatus.Ok, (await GetReportAsync(phone, commute.Id)).Lines[0].Status);

        _factory.Services.GetRequiredService<PollStatus>().LastSuccessAt = DateTime.UtcNow.AddMinutes(-11);
        Assert.Equal(LineStatus.Unavailable, (await GetReportAsync(phone, commute.Id)).Lines[0].Status);
    }

    [Fact]
    public async Task Lets_a_browser_ask_before_sending_the_secret()
    {
        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/commutes");
        preflight.Headers.Add("Origin", "http://localhost:8081");
        preflight.Headers.Add("Access-Control-Request-Method", "PUT");
        preflight.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");

        var response = await CreateClient(null).SendAsync(preflight);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(["*"], response.Headers.GetValues("Access-Control-Allow-Origin"));
    }

    private static string Secret(char character) => new(character, 43);

    private static TransitAlert Alert(string id, string route, string header, string effect) =>
        new(id, header, "", effect, "UnknownCause", [route], [], null, null);

    /// <summary>Does what the polling service does after reading the feed.</summary>
    private async Task RecordAsync(params TransitAlert[] alerts)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AlertRecorder>().RecordAsync(alerts, DateTime.UtcNow);
        scope.ServiceProvider.GetRequiredService<PollStatus>().LastSuccessAt = DateTime.UtcNow;
    }

    private static async Task<CommuteReport> GetReportAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<CommuteReport>($"/api/commutes/{id}/report", JsonOptions))!;

    private HttpClient CreateClient(string? secret) => _factory.CreateDevice(secret);

    private static async Task<CommuteResponse> CreateAsync(HttpClient client, CommuteRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/commutes", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CommuteResponse>())!;
    }

    private static async Task<List<CommuteResponse>> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<CommuteResponse>>("/api/commutes"))!;
}
