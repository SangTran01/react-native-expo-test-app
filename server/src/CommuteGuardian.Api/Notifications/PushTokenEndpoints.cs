using System.Security.Claims;
using System.Text.RegularExpressions;
using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Api.Notifications;

public sealed record PushTokenRequest(string? Token);

/// <summary>Turns notifications on and off for the calling device.</summary>
public static partial class PushTokenEndpoints
{
    public const string RateLimit = "push-token";

    public static void MapPushTokenEndpoints(this IEndpointRouteBuilder app)
    {
        var pushToken = app.MapGroup("/api/push-token").RequireAuthorization().RequireRateLimiting(RateLimit);
        pushToken.MapGet("", GetAsync);
        pushToken.MapPut("", SaveAsync);
        pushToken.MapDelete("", DeleteAsync);
        app.MapPost("/api/commutes/{id:guid}/demo", StartDemoAsync).RequireAuthorization().RequireRateLimiting(RateLimit);
        app.MapDelete("/api/demo", StopDemo).RequireAuthorization().RequireRateLimiting(RateLimit);
    }

    private static async Task<IResult> GetAsync(
        ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var deviceHash = user.GetDeviceHash();
        return Results.Ok(new
        {
            Enabled = await db.PushDevices.AnyAsync(device => device.DeviceHash == deviceHash, cancellationToken),
        });
    }

    private static async Task<IResult> SaveAsync(
        PushTokenRequest request, ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (request.Token is not { } token || !ExpoToken().IsMatch(token))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["token"] = ["Send an Expo push token."] });
        }

        // A phone that lost its secret comes back as a new device, and must not be notified twice.
        var deviceHash = user.GetDeviceHash();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.PushDevices
            .Where(device => device.PushToken == token || device.DeviceHash == deviceHash)
            .ExecuteDeleteAsync(cancellationToken);
        db.PushDevices.Add(new PushDevice
        {
            DeviceHash = deviceHash,
            PushToken = token,
            UpdatedAt = clock.GetUtcNow().UtcDateTime,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteAsync(
        ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var deviceHash = user.GetDeviceHash();
        await db.PushDevices.Where(device => device.DeviceHash == deviceHash).ExecuteDeleteAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>Plays a made-up delay on a commute, which the app shows while its notifications arrive.</summary>
    private static async Task<IResult> StartDemoAsync(
        Guid id, ClaimsPrincipal user, AppDbContext db, DemoSender demo, CancellationToken cancellationToken)
    {
        var deviceHash = user.GetDeviceHash();
        var commute = await db.Commutes.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == id && item.DeviceHash == deviceHash, cancellationToken);
        var device = await db.PushDevices.AsNoTracking()
            .SingleOrDefaultAsync(item => item.DeviceHash == deviceHash, cancellationToken);
        return commute is null ? Results.NotFound() : Results.Ok(demo.Start(commute, device));
    }

    private static IResult StopDemo(ClaimsPrincipal user, DemoSender demo)
    {
        demo.Stop(user.GetDeviceHash());
        return Results.NoContent();
    }

    [GeneratedRegex(@"\AExpo(?:nent)?PushToken\[[A-Za-z0-9_-]{1,100}\]\z")]
    private static partial Regex ExpoToken();
}
