using System.Security.Claims;
using CommuteGuardian.Api.Data;
using CommuteGuardian.Api.Reports;
using Microsoft.EntityFrameworkCore;

namespace CommuteGuardian.Api.Commutes;

public static class CommuteEndpoints
{
    public const string CreateRateLimit = "create-commute";

    private const int MaxCommutesPerDevice = 20;

    public static void MapCommuteEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/lines", () =>
            LineCatalog.Lines.Select(line => new { line.Id, line.Name, line.Agency, line.Directions }));

        var commutes = app.MapGroup("/api/commutes").RequireAuthorization();
        commutes.MapGet("", ListAsync);
        commutes.MapPost("", CreateAsync).RequireRateLimiting(CreateRateLimit);
        commutes.MapGet("{id:guid}/report", ReportAsync);
        commutes.MapPut("{id:guid}", ReplaceAsync);
        commutes.MapDelete("{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var deviceHash = user.GetDeviceHash();
        var commutes = await db.Commutes.AsNoTracking()
            .Where(commute => commute.DeviceHash == deviceHash)
            .OrderBy(commute => commute.CreatedAt)
            .ToListAsync(cancellationToken);
        return Results.Ok(commutes.Select(CommuteResponse.From));
    }

    private static async Task<IResult> CreateAsync(
        CommuteRequest request, ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!request.TryGetDetails(out var details, out var errors))
        {
            return Results.ValidationProblem(errors);
        }

        var deviceHash = user.GetDeviceHash();
        if (await db.Commutes.CountAsync(commute => commute.DeviceHash == deviceHash, cancellationToken) >= MaxCommutesPerDevice)
        {
            return Results.Problem(
                $"A device can save up to {MaxCommutesPerDevice} commutes.", statusCode: StatusCodes.Status409Conflict);
        }

        var commute = new Commute
        {
            DeviceHash = deviceHash,
            Name = details.Name,
            Lines = details.Lines,
            Days = details.Days,
            LeaveFrom = details.LeaveFrom,
            LeaveUntil = details.LeaveUntil,
            Arrival = details.Arrival,
            RemindMinutes = details.RemindMinutes,
            Enabled = details.Enabled,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.Commutes.Add(commute);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(CommuteResponse.From(commute), statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> ReportAsync(
        Guid id, ClaimsPrincipal user, AppDbContext db, CommuteReporter reporter, CancellationToken cancellationToken)
    {
        var deviceHash = user.GetDeviceHash();
        var commute = await db.Commutes.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == id && item.DeviceHash == deviceHash, cancellationToken);
        return commute is null
            ? Results.NotFound()
            : Results.Ok(await reporter.CreateAsync(commute, cancellationToken));
    }

    private static async Task<IResult> ReplaceAsync(
        Guid id, CommuteRequest request, ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!request.TryGetDetails(out var details, out var errors))
        {
            return Results.ValidationProblem(errors);
        }

        var deviceHash = user.GetDeviceHash();
        var commute = await db.Commutes.SingleOrDefaultAsync(
            item => item.Id == id && item.DeviceHash == deviceHash, cancellationToken);
        if (commute is null)
        {
            return Results.NotFound();
        }

        var isMoved = commute.LeaveFrom != details.LeaveFrom;
        commute.Name = details.Name;
        commute.Lines = details.Lines;
        commute.Days = details.Days;
        commute.LeaveFrom = details.LeaveFrom;
        commute.LeaveUntil = details.LeaveUntil;
        commute.Arrival = details.Arrival;
        commute.RemindMinutes = details.RemindMinutes;
        commute.Enabled = details.Enabled;
        await db.SaveChangesAsync(cancellationToken);

        if (isMoved)
        {
            // Leaving at another time is a new trip, so what was sent about the old one no longer counts.
            var today = DateOnly.FromDateTime(clock.GetTorontoNow());
            await db.SentNotifications
                .Where(notification => notification.CommuteId == id && notification.TravelDate >= today)
                .ExecuteDeleteAsync(cancellationToken);
        }

        return Results.Ok(CommuteResponse.From(commute));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var deviceHash = user.GetDeviceHash();
        var deleted = await db.Commutes
            .Where(commute => commute.Id == id && commute.DeviceHash == deviceHash)
            .ExecuteDeleteAsync(cancellationToken);
        return deleted == 0 ? Results.NotFound() : Results.NoContent();
    }
}
