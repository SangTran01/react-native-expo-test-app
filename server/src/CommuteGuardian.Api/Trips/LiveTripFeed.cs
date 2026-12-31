using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using TransitRealtime;

namespace CommuteGuardian.Api.Trips;

/// <param name="BoardAt">When a vehicle should reach the stop to get on at, in UTC.</param>
/// <param name="AlightAt">When it should reach the stop to get off at, or null if the feed doesn't say.</param>
/// <param name="BeThereAt">When to be at the stop, if that is before <paramref name="BoardAt"/> in case it makes up time.</param>
public sealed record LiveDeparture(DateTime BoardAt, DateTime? AlightAt, DateTime? BeThereAt = null);

/// <summary>
/// Reads when TTC streetcars and buses should reach their stops. The feed is large, so it is read only
/// when someone needs it, and shared for a short time.
/// </summary>
public sealed class LiveTripFeed : IDisposable
{
    public const string ClientName = "ttc-trips";

    private static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(30);

    // Older predictions than this could send someone out for a streetcar that has gone.
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(3);

    // Some streetcars turn off partway, on a branch or a short trip. A single unknown stop could just be a temporary one.
    private const int MaxOtherStops = 1;

    private readonly IHttpClientFactory _clients;
    private readonly Uri _url;
    private readonly TimeProvider _clock;
    private readonly ILogger<LiveTripFeed> _logger;
    private readonly TimedCache<ILookup<string, TripUpdate>> _trips;

    public LiveTripFeed(IHttpClientFactory clients, IOptions<TtcFeedOptions> options, TimeProvider clock, ILogger<LiveTripFeed> logger)
    {
        (_clients, _url, _clock, _logger) = (clients, options.Value.TripsUrl, clock, logger);
        _trips = new TimedCache<ILookup<string, TripUpdate>>(ReadEvery, clock, ReadAsync);
    }

    /// <summary>Returns the vehicles due where someone gets on a line, soonest first, or none if live times aren't available.</summary>
    public async Task<List<LiveDeparture>> GetDeparturesAsync(CommuteLine line, CancellationToken cancellationToken)
    {
        if (LineCatalog.GetTtcRouteId(line.LineId) is not { } routeId || line.StopIds.Count == 0)
        {
            return [];
        }

        var trips = await _trips.GetAsync(cancellationToken);
        return (trips?[routeId] ?? [])
            .Select(trip => FindDeparture(trip, line.StopIds))
            .OfType<LiveDeparture>()
            .OrderBy(departure => departure.BoardAt)
            .ToList();
    }

    public void Dispose() => _trips.Dispose();

    private async Task<ILookup<string, TripUpdate>?> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var feed = FeedMessage.Parser.ParseFrom(
                await _clients.CreateClient(ClientName).GetByteArrayAsync(_url, cancellationToken));
            return _clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds((long)feed.Header.Timestamp) > MaxAge
                ? null
                : feed.Entity
                    .Where(entity => entity.TripUpdate is not null && !entity.IsDeleted)
                    .Select(entity => entity.TripUpdate)
                    .Where(trip => trip.Trip.ScheduleRelationship
                        is not (TripDescriptor.Types.ScheduleRelationship.Canceled or TripDescriptor.Types.ScheduleRelationship.Deleted))
                    .ToLookup(trip => trip.Trip.RouteId);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or InvalidProtocolBufferException or OperationCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Live TTC times could not be read: {Error}", exception.GetType().Name);
            return null;
        }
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
