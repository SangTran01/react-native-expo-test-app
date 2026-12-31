using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Go;
using CommuteGuardian.Api.Notifications;
using CommuteGuardian.Api.Reports;
using CommuteGuardian.Api.Trips;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Database")));
builder.Services.AddOptions<TtcFeedOptions>()
    .BindConfiguration("TtcFeed")
    .Validate(
        feed => feed.AlertsUrl is not null && feed.TripsUrl is not null && feed.PollInterval >= TimeSpan.FromSeconds(30),
        "TtcFeed needs an AlertsUrl, a TripsUrl and a PollInterval of at least 30 seconds.")
    .ValidateOnStart();
builder.Services.AddHttpClient<TtcFeedClient>(http =>
{
    http.Timeout = TimeSpan.FromSeconds(20);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("CommuteAlerts/1.0");
});
builder.Services.AddHttpClient(LiveTripFeed.ClientName, http =>
{
    http.Timeout = TimeSpan.FromSeconds(12);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("CommuteAlerts/1.0");
});
builder.Services.AddSingleton<LiveTripFeed>();
builder.Services.AddOptions<GoTransitOptions>().BindConfiguration("GoTransit");
builder.Services.AddHttpClient(GoClient.ClientName, http =>
{
    http.Timeout = TimeSpan.FromSeconds(12);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("CommuteAlerts/1.0");
})
    // The key is part of the URL, so requests must not be logged.
    .RemoveAllLoggers();
builder.Services.AddSingleton<GoClient>();
builder.Services.AddSingleton<GoTrains>();
builder.Services.AddSingleton<DepartureFinder>();
builder.Services.AddHttpClient<TransitousClient>(http =>
{
    var transitous = builder.Configuration.GetRequiredSection("Transitous").Get<TransitousOptions>()!;
    http.BaseAddress = transitous.BaseUrl;
    http.Timeout = TimeSpan.FromSeconds(12);
    http.DefaultRequestHeaders.UserAgent.ParseAdd(
        "CommuteAlerts/1.0" + (transitous.Contact is { Length: > 0 } contact ? $" ({contact})" : ""));
});
builder.Services.AddScoped<TripPlanner>();
builder.Services.AddHttpClient<ExpoPushClient>(http =>
{
    var expo = builder.Configuration.GetRequiredSection("ExpoPush").Get<ExpoPushOptions>()!;
    http.BaseAddress = expo.BaseUrl;
    http.Timeout = TimeSpan.FromSeconds(12);
    if (expo.AccessToken is { Length: > 0 } token)
    {
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
});
builder.Services.AddScoped<CommuteNotifier>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(services =>
    new PollStatus { Go = services.GetRequiredService<IOptions<GoTransitOptions>>().Value.IsEnabled ? new AgencyStatus() : null });
builder.Services.AddScoped<AlertRecorder>();
builder.Services.AddScoped<ProblemFinder>();
builder.Services.AddScoped<CommuteReporter>();
builder.Services.AddScoped<LeaveTimeEstimator>();
builder.Services.AddScoped<WaitTracker>();
builder.Services.AddSingleton<DemoSender>();
builder.Services.AddHostedService<AlertPollingService>();
builder.Services.AddAuthentication(DeviceAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DeviceAuthenticationHandler>(DeviceAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Anyone can make up a device secret, so cap new commutes across all devices.
    options.AddFixedWindowLimiter(CommuteEndpoints.CreateRateLimit, limiter =>
    {
        limiter.PermitLimit = 60;
        limiter.Window = TimeSpan.FromMinutes(1);
    });
    options.AddFixedWindowLimiter(TripEndpoints.PlacesRateLimit, limiter =>
    {
        limiter.PermitLimit = 120;
        limiter.Window = TimeSpan.FromMinutes(1);
    });
    options.AddFixedWindowLimiter(PushTokenEndpoints.RateLimit, limiter =>
    {
        limiter.PermitLimit = 60;
        limiter.Window = TimeSpan.FromMinutes(1);
    });
    // Transitous allows about 720 plans a day, and each search uses two.
    options.AddFixedWindowLimiter(TripEndpoints.RoutesRateLimit, limiter =>
    {
        limiter.PermitLimit = 300;
        limiter.Window = TimeSpan.FromDays(1);
    });
});
// Lets the app's web version call the API. Any site may, because requests are
// authorized by a secret the caller must hold, not by cookies.
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 32 * 1024);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

// CORS comes first so that error responses are readable by the web version too.
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/health", (PollStatus status) => status);

app.MapGet("/api/alerts", async (
    AppDbContext db, string? agency, string? route, bool includeCleared = false, CancellationToken cancellationToken = default) =>
    await db.Alerts.AsNoTracking()
        .Where(alert => includeCleared || alert.ClearedAt == null)
        .Where(alert => agency == null || alert.Agency == agency)
        .Where(alert => route == null || alert.Routes.Contains(route))
        .OrderByDescending(alert => alert.FirstSeenAt)
        .Take(200)
        .Select(alert => new
        {
            alert.Id,
            alert.Agency,
            alert.Category,
            alert.Header,
            alert.Description,
            alert.Effect,
            alert.Cause,
            alert.Routes,
            alert.Trips,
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
app.MapTripEndpoints();
app.MapPushTokenEndpoints();
app.MapNotificationEndpoints();

app.Run();
