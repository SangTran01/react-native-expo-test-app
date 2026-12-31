using System.Collections.Concurrent;
using CommuteGuardian.Api.Commutes;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using TransitRealtime;

namespace CommuteGuardian.Api.Go;

/// <summary>A GO train or bus between two stops. All times are in UTC.</summary>
/// <param name="BoardAt">When it should leave the first stop: the live time if there is one, or else the timetable's.</param>
/// <param name="IsLive">Whether GO is tracking it and it hasn't left the first stop. GO starts to about 30 minutes before the trip begins.</param>
/// <param name="IsCancelled">Whether it doesn't run, or skips one of the two stops.</param>
/// <param name="HasArrived">Whether it has been at both stops.</param>
public sealed record GoTrain(
    string Number, DateTime ScheduledAt, DateTime BoardAt, DateTime ScheduledAlightAt, DateTime AlightAt,
    bool IsLive, bool IsCancelled, bool HasArrived = false)
{
    // On 2026-12-31, trains that were 3 minutes late made up more than 2 of them within 20 minutes.
    private static readonly TimeSpan MaxCatchUp = TimeSpan.FromMinutes(5);

    /// <summary>When to be there. A late train can make up time, and missing one can cost an hour.</summary>
    public DateTime BeThereAt => BoardAt - MaxCatchUp > ScheduledAt ? BoardAt - MaxCatchUp : ScheduledAt;

    /// <summary>How late it is at the first stop, or at the second one after that.</summary>
    public int MinutesLate => (int)(IsLive ? BoardAt - ScheduledAt : AlightAt - ScheduledAlightAt).TotalMinutes;
}

/// <summary>What GO says right now about the trips under way and those that aren't running as planned.</summary>
public sealed record GoSnapshot(List<TripUpdate> Trips, List<GoException> Exceptions);

/// <summary>Combines GO's timetable with its live times and cancellations.</summary>
public sealed class GoTrains : IDisposable
{
    private static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(30);

    // Older predictions than this could send someone out for a train that has gone.
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(3);

    // The timetable for a day can change, for example when snow is forecast.
    private static readonly TimeSpan TimetableLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(2);

    // GO lists about four hours from the time asked for. Trains before that are still found if they are running late.
    private static readonly TimeSpan LookBack = TimeSpan.FromMinutes(30);

    private readonly GoClient _client;
    private readonly GoTransitOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<GoTrains> _logger;
    private readonly TimedCache<GoSnapshot> _live;
    private readonly ConcurrentDictionary<(DateTime Start, string From, string To), (DateTimeOffset Until, List<GoTimetableTrip>? Trips)> _timetables = [];

    public GoTrains(GoClient client, IOptions<GoTransitOptions> options, TimeProvider clock, ILogger<GoTrains> logger)
    {
        (_client, _options, _clock, _logger) = (client, options.Value, clock, logger);
        _live = new TimedCache<GoSnapshot>(ReadEvery, clock, ReadSnapshotAsync);
    }

    /// <summary>Returns null if GO can't be read, or there is no key for it.</summary>
    public async Task<GoSnapshot?> GetSnapshotAsync(CancellationToken cancellationToken) =>
        _options.IsEnabled ? await _live.GetAsync(cancellationToken) : null;

    /// <summary>
    /// Returns the trains for one line of a commute on a day, soonest first, including cancelled ones.
    /// Returns null if the line isn't GO's, its stops aren't known, or GO can't be read.
    /// </summary>
    public async Task<List<GoTrain>?> GetTrainsAsync(
        Commute commute, CommuteLine line, DateOnly date, CancellationToken cancellationToken)
    {
        if (!_options.IsEnabled
            || LineCatalog.GetFeedRoute(line.LineId) is not { Agency: Agencies.Go, RouteId: var routeId }
            || line.StopIds.Count < 2)
        {
            return null;
        }

        var (from, to) = (line.StopIds[0], line.StopIds[^1]);
        var boardAt = date.ToDateTime(commute.LeaveFrom).AddMinutes(line.Ride?.BoardAfterMinutes ?? 0);
        // On the hour, so that commutes at different times can share it.
        var start = (boardAt - LookBack).Date.AddHours((boardAt - LookBack).Hour);
        var timetable = GetTimetableAsync(start, from, to, cancellationToken);
        var snapshot = await _live.GetAsync(cancellationToken);
        return Combine((await timetable)?.Where(trip => trip.Line == routeId), snapshot, routeId, from, to);
    }

    public void Dispose() => _live.Dispose();

    private static List<GoTrain>? Combine(
        IEnumerable<GoTimetableTrip>? timetable, GoSnapshot? snapshot, string routeId, string from, string to)
    {
        if (timetable is null && snapshot is null)
        {
            return null;
        }

        var live = (snapshot?.Trips ?? [])
            .Where(trip => GetRouteId(trip) == routeId)
            .DistinctBy(GetNumber)
            .ToDictionary(GetNumber);
        var trains = new List<GoTrain>();
        foreach (var trip in timetable ?? [])
        {
            live.Remove(trip.Number, out var update);
            trains.Add(Overlay(trip, update, from, to));
        }

        // Extra trains aren't always in the timetable, and it may not be available.
        trains.AddRange(live.Values.Select(update => FromLive(update, from, to)).OfType<GoTrain>());

        var cancelled = (snapshot?.Exceptions ?? [])
            .Where(trip => trip.Cancelled
                || (trip.Stop ?? []).Any(stop => stop.Cancelled && (stop.Code == from || stop.Code == to)))
            .Select(trip => trip.TripNumber)
            .ToHashSet();
        return trains
            .Select(train => cancelled.Contains(train.Number) ? train with { IsCancelled = true } : train)
            .OrderBy(train => train.BoardAt)
            .ToList();
    }

    private static GoTrain Overlay(GoTimetableTrip trip, TripUpdate? update, string from, string to)
    {
        var train = new GoTrain(trip.Number, trip.BoardAt, trip.BoardAt, trip.AlightAt, trip.AlightAt, IsLive: false, IsCancelled: false);
        if (update is null)
        {
            return train;
        }

        if (IsCancelled(update, from, to))
        {
            return train with { IsCancelled = true };
        }

        var alight = FindStop(update, to);
        if (FindStop(update, from) is not { } board)
        {
            // Stops are removed once they have been passed.
            return alight is null
                ? train with { HasArrived = true }
                : train with { BoardAt = Earlier(trip.BoardAt, alight.Value.Time), AlightAt = alight.Value.Time };
        }

        // Trains don't leave before the time in the timetable.
        return train with
        {
            BoardAt = Later(board.Time, trip.BoardAt),
            AlightAt = Later(alight?.Time ?? trip.AlightAt + board.Delay, trip.BoardAt),
            IsLive = true,
        };
    }

    private static GoTrain? FromLive(TripUpdate update, string from, string to) =>
        FindStop(update, from) is { } board && FindStop(update, to) is { } alight && board.Time < alight.Time
            ? new GoTrain(
                GetNumber(update), board.Time - board.Delay, Later(board.Time, board.Time - board.Delay), alight.Time - alight.Delay, alight.Time,
                IsLive: true, IsCancelled(update, from, to))
            : null;

    private static bool IsCancelled(TripUpdate update, string from, string to) =>
        update.Trip.ScheduleRelationship
            is TripDescriptor.Types.ScheduleRelationship.Canceled or TripDescriptor.Types.ScheduleRelationship.Deleted
        || update.StopTimeUpdate.Any(stop => (stop.StopId == from || stop.StopId == to)
            && stop.ScheduleRelationship == TripUpdate.Types.StopTimeUpdate.Types.ScheduleRelationship.Skipped);

    private static (DateTime Time, TimeSpan Delay)? FindStop(TripUpdate update, string stopId)
    {
        var stop = update.StopTimeUpdate.FirstOrDefault(stop => stop.StopId == stopId);
        var time = stop?.Departure is { Time: > 0 } departure ? departure : stop?.Arrival;
        return time is { Time: > 0 }
            ? (DateTimeOffset.FromUnixTimeSeconds(time.Time).UtcDateTime, TimeSpan.FromSeconds(time.Delay))
            : null;
    }

    private static DateTime Earlier(DateTime first, DateTime second) => first < second ? first : second;

    private static DateTime Later(DateTime first, DateTime second) => first > second ? first : second;

    /// <summary>Returns "LW" for "01270427-LW", which starts with the timetable's dates.</summary>
    public static string GetRouteId(TripUpdate trip) => trip.Trip.RouteId[(trip.Trip.RouteId.LastIndexOf('-') + 1)..];

    /// <summary>Returns "1258" for "20270106-LW-1258", as in the rest of the API.</summary>
    public static string GetNumber(TripUpdate trip) => trip.Trip.TripId[(trip.Trip.TripId.LastIndexOf('-') + 1)..];

    private async Task<GoSnapshot?> ReadSnapshotAsync(CancellationToken cancellationToken)
    {
        try
        {
            var exceptions = _client.GetExceptionsAsync(cancellationToken);
            var feed = await _client.GetTripUpdatesAsync(cancellationToken);
            var isOld = _clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds((long)feed.Header.Timestamp) > MaxAge;
            var snapshot = new GoSnapshot(
                feed.Entity.Where(entity => entity.TripUpdate is not null && !entity.IsDeleted).Select(entity => entity.TripUpdate).ToList(),
                await exceptions);
            return isOld ? null : snapshot;
        }
        catch (Exception exception) when (IsReadError(exception, cancellationToken))
        {
            _logger.LogWarning("Live GO times could not be read: {Error}", exception.GetType().Name);
            return null;
        }
    }

    private async Task<List<GoTimetableTrip>?> GetTimetableAsync(
        DateTime start, string from, string to, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        if (_timetables.TryGetValue((start, from, to), out var known) && now < known.Until)
        {
            return known.Trips;
        }

        foreach (var (key, old) in _timetables)
        {
            if (now >= old.Until)
            {
                _timetables.TryRemove(key, out _);
            }
        }

        List<GoTimetableTrip>? trips = null;
        try
        {
            trips = await _client.GetTimetableAsync(start, from, to, cancellationToken);
        }
        catch (Exception exception) when (IsReadError(exception, cancellationToken))
        {
            _logger.LogWarning("A GO timetable could not be read: {Error}", exception.GetType().Name);
        }

        _timetables[(start, from, to)] = (now + (trips is null ? RetryAfter : TimetableLifetime), trips);
        return trips;
    }

    private static bool IsReadError(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or InvalidDataException or InvalidProtocolBufferException
            or System.Text.Json.JsonException or FormatException or OperationCanceledException
        && !cancellationToken.IsCancellationRequested;
}
