using System.Text.Json.Serialization;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Database")));
builder.Services.AddOptions<TtcFeedOptions>()
    .BindConfiguration("TtcFeed")
    .Validate(
        feed => feed.AlertsUrl is not null && feed.PollInterval >= TimeSpan.FromSeconds(30),
        "TtcFeed needs an AlertsUrl and a PollInterval of at least 30 seconds.")
    .ValidateOnStart();
builder.Services.AddHttpClient<TtcFeedClient>(http =>
{
    http.Timeout = TimeSpan.FromSeconds(20);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("CommuteGuardian/1.0");
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PollStatus>();
builder.Services.AddScoped<AlertRecorder>();
builder.Services.AddHostedService<AlertPollingService>();
builder.Services.AddAuthentication(DeviceAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DeviceAuthenticationHandler>(DeviceAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.MapGet("/health", (PollStatus status) => status);

app.MapGet("/api/alerts", async (
    AppDbContext db, string? route, bool includeCleared = false, CancellationToken cancellationToken = default) =>
    await db.Alerts.AsNoTracking()
        .Where(alert => includeCleared || alert.ClearedAt == null)
        .Where(alert => route == null || alert.Routes.Contains(route))
        .OrderByDescending(alert => alert.FirstSeenAt)
        .Take(200)
        .Select(alert => new
        {
            alert.Id,
            alert.Header,
            alert.Description,
            alert.Effect,
            alert.Cause,
            alert.Routes,
            alert.ActiveFrom,
            alert.ActiveUntil,
            alert.FirstSeenAt,
            alert.LastSeenAt,
            alert.ClearedAt,
        })
        .ToListAsync(cancellationToken));

app.MapGet("/api/alerts/{id:int}/changes", async (AppDbContext db, int id, CancellationToken cancellationToken) =>
    await db.AlertChanges.AsNoTracking()
        .Where(change => change.AlertRecordId == id)
        .OrderBy(change => change.Id)
        .Select(change => new { change.Kind, change.At, change.Header, change.Description, change.Effect })
        .ToListAsync(cancellationToken));

app.MapCommuteEndpoints();

app.Run();
