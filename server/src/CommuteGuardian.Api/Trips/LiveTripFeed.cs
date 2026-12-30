using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using TransitRealtime;

namespace CommuteGuardian.Api.Trips;

/// <param name="BoardAt">When a vehicle should reach the stop to get on at, in UTC.</param>
/// <param name="AlightAt">When it should reach the stop to get off at, or null if the feed doesn't say.</param>
public sealed record LiveDeparture(DateTime BoardAt, DateTime? AlightAt);

/// <summary>
/// Reads when TTC streetcars and buses should reach their stops. The feed is large, so it is read only
/// when someone needs it, and shared for a short time.
/// </summary>
public sealed class LiveTripFeed(
    IHttpClientFactory clients, IOptions<TtcFeedOptions> options, TimeProvider clock, ILogger<LiveTripFeed> logger) : IDisposable
{
    public const string ClientName = "ttc-trips";

    private static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(30);

    // Older predictions than this could send someone out for a streetcar that has gone.
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(3);

    // Some streetcars turn off partway, on a branch or a short trip. A single unknown stop could just be a temporary one.
    private const int MaxOtherStops = 1;

    private readonly SemaphoreSlim _reading = new(1, 1);
    private DateTimeOffset _readAt = DateTimeOffset.MinValue;
    private ILookup<string, TripUpdate>? _trips;

    /// <summary>Returns the vehicles due where someone gets on a line, soonest first, or none if live times aren't available.</summary>
    public async Task<List<LiveDeparture>> GetDeparturesAsync(CommuteLine line, CancellationToken cancellationToken)
    {
        if (LineCatalog.GetTtcRouteId(line.LineId) is not { } routeId || line.StopIds.Count == 0)
        {
            return [];
        }

        var trips = await GetTripsAsync(cancellationToken);
        return (trips?[routeId] ?? [])
            .Select(trip => FindDeparture(trip, line.StopIds))
            .OfType<LiveDeparture>()
            .OrderBy(departure => departure.BoardAt)
            .ToList();
    }

    public void Dispose() => _reading.Dispose();

    private async Task<ILookup<string, TripUpdate>?> GetTripsAsync(CancellationToken cancellationToken)
    {
        await _reading.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            if (now - _readAt >= ReadEvery)
            {
                // Set first, so that a feed that is down isn't asked again straight away.
                _readAt = now;
                _trips = null;
                _trips = await ReadAsync(now, cancellationToken);
            }

            return _trips;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or InvalidProtocolBufferException or OperationCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Live TTC times could not be read: {Error}", exception.GetType().Name);
            return null;
        }
        finally
        {
            _reading.Release();
        }
    }

    private async Task<ILookup<string, TripUpdate>?> ReadAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var bytes = await clients.CreateClient(ClientName).GetByteArrayAsync(options.Value.TripsUrl, cancellationToken);
        var feed = FeedMessage.Parser.ParseFrom(bytes);
        return now - DateTimeOffset.FromUnixTimeSeconds((long)feed.Header.Timestamp) > MaxAge
            ? null
            : feed.Entity
                .Where(entity => entity.TripUpdate is not null && !entity.IsDeleted)
                .Select(entity => entity.TripUpdate)
                .Where(trip => trip.Trip.ScheduleRelationship
                    is not (TripDescriptor.Types.ScheduleRelationship.Canceled or TripDescriptor.Types.ScheduleRelationship.Deleted))
                .ToLookup(trip => trip.Trip.RouteId);
    }

    /// <summary>Returns null if the vehicle doesn't stop there, or then leaves the route.</summary>
    private static LiveDeparture? FindDeparture(TripUpdate trip, List<string> stopIds)
    {
        DateTime? boardAt = null;
        var otherStops = 0;
        foreach (var stop in trip.StopTimeUpdate)
        {
            if (GetTime(stop) is not { } time)
            {
                continue;
            }

            if (boardAt is null && stop.StopId == stopIds[0])
            {
                boardAt = time;
            }
            else if (boardAt is not null && stop.StopId == stopIds[^1])
            {
                return new LiveDeparture(boardAt.Value, time);
            }
            else if (boardAt is not null && !stopIds.Contains(stop.StopId) && ++otherStops > MaxOtherStops)
            {
                return null;
            }
        }

        return boardAt is null ? null : new LiveDeparture(boardAt.Value, null);
    }

    private static DateTime? GetTime(TripUpdate.Types.StopTimeUpdate stop)
    {
        var seconds = stop.Arrival is { Time: > 0 } arrival ? arrival.Time : stop.Departure?.Time ?? 0;
        return seconds <= 0 || stop.ScheduleRelationship == TripUpdate.Types.StopTimeUpdate.Types.ScheduleRelationship.Skipped
            ? null
            : DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
    }
}
