using System.Globalization;
using System.Text.Json;
using CommuteGuardian.Api.Commutes;

namespace CommuteGuardian.Api.Trips;

public sealed record PlaceSearchRequest(string? Text);

/// <summary>Send either when to leave or when to arrive.</summary>
/// <param name="LeaveAt">Toronto local time, such as "07:45", as is <paramref name="ArriveBy"/>.</param>
public sealed record RouteSearchRequest(Coordinates? From, Coordinates? To, string? LeaveAt = null, string? ArriveBy = null);

/// <summary>
/// Place and route searches. They are POST requests so that addresses and locations stay out of
/// URLs, which hosts log. Nothing sent here is stored.
/// </summary>
public static class TripEndpoints
{
    public const string PlacesRateLimit = "search-places";
    public const string RoutesRateLimit = "search-routes";

    private const int MinTextLength = 3;
    private const int MaxTextLength = 100;

    public static void MapTripEndpoints(this IEndpointRouteBuilder app)
    {
        var trips = app.MapGroup("/api").RequireAuthorization();
        trips.MapPost("places/search", FindPlacesAsync).RequireRateLimiting(PlacesRateLimit);
        trips.MapPost("routes/search", PlanAsync).RequireRateLimiting(RoutesRateLimit);
    }

    private static async Task<IResult> FindPlacesAsync(
        PlaceSearchRequest request, TripPlanner planner, ILogger<TripPlanner> logger, CancellationToken cancellationToken)
    {
        var text = request.Text?.Trim() ?? "";
        return text.Length is < MinTextLength or > MaxTextLength
            ? Invalid("text", $"Enter {MinTextLength} to {MaxTextLength} characters.")
            : await RunAsync(() => planner.FindPlacesAsync(text, cancellationToken), logger, cancellationToken);
    }

    private static async Task<IResult> PlanAsync(
        RouteSearchRequest request, TripPlanner planner, ILogger<TripPlanner> logger, CancellationToken cancellationToken)
    {
        if (request.From is not { } from || request.To is not { } to)
        {
            return Invalid("from", "Choose where the trip starts and ends.");
        }

        var arriveBy = request.ArriveBy is not null;
        return (request.LeaveAt is null) == arriveBy
            && TimeOnly.TryParseExact(
                request.ArriveBy ?? request.LeaveAt,
                CommuteResponse.TimeFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var time)
            ? await RunAsync(() => planner.PlanAsync(from, to, time, arriveBy, cancellationToken), logger, cancellationToken)
            : Invalid("leaveAt", "Enter a time to leave or to arrive by, such as 07:45.");
    }

    private static async Task<IResult> RunAsync<T>(
        Func<Task<T>> search, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            return Results.Ok(await search());
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException or OperationCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            // Only the type is logged, because the details could include a location.
            logger.LogWarning("Transitous could not be used: {Error}", exception.GetType().Name);
            return Results.Problem("The trip planner isn't available.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static IResult Invalid(string field, string problem) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [problem] });
}
