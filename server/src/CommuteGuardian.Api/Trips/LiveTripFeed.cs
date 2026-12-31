using CommuteGuardian.Api.Alerts;
using CommuteGuardian.Api.Commutes;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using TransitRealtime;

namespace CommuteGuardian.Api.Trips;

/// <param name="BoardAt">When a vehicle should reach the stop to get on at, in UTC.</param>
/// <param name="AlightAt">When it should reach the stop to get off at, or null if the feed doesn't say.</param>
/// <param name="BeThereAt">When to be at the stop, if that is before <paramref name="BoardAt"/> in case it makes up time.</param>
public sealed record LiveDeparture(string TripId, DateTime BoardAt, DateTime? AlightAt, DateTime? BeThereAt = null);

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

    // The feed lists stops up to about 30 minutes ahead, so a trip whose last one is sooner than this really ends there.
    private static readonly TimeSpan ListsStopsFor = TimeSpan.FromMinutes(25);

    // The last stop can be missing from the feed, such as a station. Any more, and the vehicle turns back early.
    private const int MaxMissingStops = 1;

    private readonly IHttpClientFactory _clients;
    private readonly Uri _url;
    private readonly TimeProvider _clock;
    private readonly ILogger<LiveTripFeed> _logger;
    private readonly TimedCache<Snapshot> _snapshots;

    public LiveTripFeed(IHttpClientFactory clients, IOptions<TtcFeedOptions> options, TimeProvider clock, ILogger<LiveTripFeed> logger)
    {
        (_clients, _url, _clock, _logger) = (clients, options.Value.TripsUrl, clock, logger);
        _snapshots = new TimedCache<Snapshot>(ReadEvery, clock, ReadAsync);
    }

    /// <summary>Returns the vehicles due where someone gets on a line, soonest first, or none if live times aren't available.</summary>
    public async Task<List<LiveDeparture>> GetDeparturesAsync(CommuteLine line, CancellationToken cancellationToken)
    {
        if (LineCatalog.GetTtcRouteId(line.LineId) is not { } routeId || line.StopIds.Count == 0)
        {
            return [];
        }

        if (await _snapshots.GetAsync(cancellationToken) is not { } snapshot)
        {
            return [];
        }

        return snapshot.Trips[routeId]
            .Select(trip => FindDeparture(trip, line.StopIds, snapshot.ReadAt + ListsStopsFor))
            .OfType<LiveDeparture>()
            .OrderBy(departure => departure.BoardAt)
            .ToList();
    }

    public void Dispose() => _snapshots.Dispose();

    private async Task<Snapshot?> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var feed = FeedMessage.Parser.ParseFrom(
                await _clients.CreateClient(ClientName).GetByteArrayAsync(_url, cancellationToken));
            var readAt = DateTimeOffset.FromUnixTimeSeconds((long)feed.Header.Timestamp);
            return _clock.GetUtcNow() - readAt > MaxAge
                ? null
                : new Snapshot(readAt.UtcDateTime, feed.Entity
                    .Where(entity => entity.TripUpdate is not null && !entity.IsDeleted)
                    .Select(entity => entity.TripUpdate)
                    .Where(trip => trip.Trip.ScheduleRelationship
                        is not (TripDescriptor.Types.ScheduleRelationship.Canceled or TripDescriptor.Types.ScheduleRelationship.Deleted))
                    .ToLookup(trip => trip.Trip.RouteId));
        }
        catch (Exception exception) when (
            exception is HttpRequestException or InvalidProtocolBufferException or OperationCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Live TTC times could not be read: {Error}", exception.GetType().Name);
            return null;
        }
    }

    /// <summary>Returns null if the vehicle doesn't stop there, or then leaves the route or turns back too early.</summary>
    /// <param name="listedUntil">A trip whose last stop is before this ends there. Later ones may go on.</param>
    private static LiveDeparture? FindDeparture(TripUpdate trip, List<string> stopIds, DateTime listedUntil)
    {
        DateTime? boardAt = null;
        var lastAt = DateTime.MinValue;
        var reached = 0;
        var otherStops = 0;
        foreach (var stop in trip.StopTimeUpdate)
        {
            if (GetTime(stop) is not { } time)
            {
                continue;
            }

            lastAt = time;
            if (boardAt is null && stop.StopId == stopIds[0])
            {
                boardAt = time;
            }
            else if (boardAt is not null && stop.StopId == stopIds[^1])
            {
                return new LiveDeparture(trip.Trip.TripId, boardAt.Value, time);
            }
            else if (boardAt is not null && stopIds.IndexOf(stop.StopId) is var index && index >= 0)
            {
                reached = Math.Max(reached, index);
            }
            else if (boardAt is not null && ++otherStops > MaxOtherStops)
            {
                return null;
            }
        }

        var turnsBack = lastAt < listedUntil && stopIds.Count - 1 - reached > MaxMissingStops;
        return boardAt is null || turnsBack ? null : new LiveDeparture(trip.Trip.TripId, boardAt.Value, null);
    }

    private static DateTime? GetTime(TripUpdate.Types.StopTimeUpdate stop)
    {
        var seconds = stop.Arrival is { Time: > 0 } arrival ? arrival.Time : stop.Departure?.Time ?? 0;
        return seconds <= 0 || stop.ScheduleRelationship == TripUpdate.Types.StopTimeUpdate.Types.ScheduleRelationship.Skipped
            ? null
            : DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
    }

    private sealed record Snapshot(DateTime ReadAt, ILookup<string, TripUpdate> Trips);
}
