using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Tests;

public sealed class AlertRecorderTests : IDisposable
{
    private static readonly DateTime Start = new(2027, 1, 4, 13, 0, 0, DateTimeKind.Utc);
    private static readonly TransitAlert Delay = new(
        "a", "Line 1: delays", "", "SignificantDelays", "TechnicalProblem", ["1"], [], Start, null);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public AlertRecorderTests()
    {
        _connection.Open();
        using var db = CreateContext();
        db.Database.Migrate();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Unchanged_alert_is_recorded_once()
    {
        Assert.Equal(new RecordResult(1, 0, 0), await RecordAsync(0, Delay));
        Assert.Equal(new RecordResult(0, 0, 0), await RecordAsync(1, Delay));

        var alert = Assert.Single(await LoadAsync());
        Assert.Equal(Start, alert.FirstSeenAt);
        Assert.Equal(DateTimeKind.Utc, alert.FirstSeenAt.Kind);
        Assert.Equal(Start.AddMinutes(1), alert.LastSeenAt);
        Assert.Equal([AlertChangeKind.Opened], alert.Changes.Select(change => change.Kind));
    }

    [Fact]
    public async Task Edited_alert_keeps_its_earlier_text()
    {
        await RecordAsync(0, Delay);
        Assert.Equal(new RecordResult(0, 1, 0), await RecordAsync(1, Delay with { Header = "Line 1: no service" }));

        var alert = Assert.Single(await LoadAsync());
        Assert.Equal(["Line 1: delays", "Line 1: no service"], alert.Changes.Select(change => change.Header));
    }

    [Fact]
    public async Task Alert_missing_from_the_feed_is_cleared_and_can_return()
    {
        var other = Delay with { SourceId = "b" };
        await RecordAsync(0, Delay, other);
        Assert.Equal(new RecordResult(0, 0, 1), await RecordAsync(1, other));
        Assert.Equal(new RecordResult(1, 0, 0), await RecordAsync(2, Delay, other));

        var records = (await LoadAsync()).Where(alert => alert.SourceId == "a").ToList();
        Assert.Equal([Start.AddMinutes(1), null], records.Select(alert => alert.ClearedAt));
    }

    [Fact]
    public async Task Repeated_id_in_one_feed_uses_the_last_entry()
    {
        await RecordAsync(0, Delay, Delay with { Header = "Newer" });

        Assert.Equal("Newer", Assert.Single(await LoadAsync()).Header);
    }

    [Fact]
    public async Task Agencies_do_not_clear_each_others_alerts()
    {
        await RecordAsync(0, Delay);
        await using (var db = CreateContext())
        {
            // The same ID on purpose, because each agency makes up its own.
            Assert.Equal(new RecordResult(1, 0, 0), await new AlertRecorder(db).RecordAsync([Delay], Start.AddMinutes(1), Agencies.Go));
        }

        Assert.Equal(new RecordResult(0, 0, 0), await RecordAsync(2, Delay));
        Assert.All(await LoadAsync(), alert => Assert.Null(alert.ClearedAt));
    }

    private async Task<RecordResult> RecordAsync(int minute, params TransitAlert[] feed)
    {
        await using var db = CreateContext();
        return await new AlertRecorder(db).RecordAsync(feed, Start.AddMinutes(minute));
    }

    private async Task<List<AlertRecord>> LoadAsync()
    {
        await using var db = CreateContext();
        return await db.Alerts.Include(alert => alert.Changes).OrderBy(alert => alert.Id).ToListAsync();
    }

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
}
