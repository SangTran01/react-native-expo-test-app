using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using TransitRealtime;

namespace CommuteGuardian.Api.Go;

/// <summary>Reads GO Transit's API. The key is part of each URL, so URLs must never be logged.</summary>
public sealed class GoClient(IHttpClientFactory clients, IOptions<GoTransitOptions> options)
{
    public const string ClientName = "go-transit";

    private const int MaxJourneys = 40;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<List<GoMessage>> GetServiceAlertsAsync(CancellationToken cancellationToken) =>
        (await GetAsync<ServiceAlerts>("ServiceUpdate/ServiceAlert/All", cancellationToken)).Messages?.Message ?? [];

    /// <summary>Returns today's trips that are cancelled, or that skip some of their stops.</summary>
    public async Task<List<GoException>> GetExceptionsAsync(CancellationToken cancellationToken) =>
        (await GetAsync<Exceptions>("ServiceUpdate/Exceptions/All", cancellationToken)).Trip ?? [];

    /// <summary>Returns the trips under way or about to start, and when they should reach each stop.</summary>
    public async Task<FeedMessage> GetTripUpdatesAsync(CancellationToken cancellationToken) =>
        FeedMessage.Parser.ParseFrom(
            await clients.CreateClient(ClientName).GetByteArrayAsync(CreateUrl("Gtfs.proto/Feed/TripUpdates"), cancellationToken));

    /// <summary>Returns the timetable between two stops without a transfer, for some hours from the given time.</summary>
    public async Task<List<GoTimetableTrip>> GetTimetableAsync(
        DateTime localTime, string fromStop, string toStop, CancellationToken cancellationToken)
    {
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"Schedule/Journey/{localTime:yyyyMMdd}/{Uri.EscapeDataString(fromStop)}/{Uri.EscapeDataString(toStop)}/{localTime:HHmm}/{MaxJourneys}");
        return ((await GetAsync<Timetable>(path, cancellationToken)).SchJourneys ?? [])
            .SelectMany(journey => journey.Services ?? [])
            .Where(service => service.Trips?.Trip is [_])
            .Select(service => new GoTimetableTrip(
                service.Trips!.Trip![0].Number, service.Trips.Trip[0].Line.Trim(), ParseTime(service.StartTime), ParseTime(service.EndTime)))
            .ToList();
    }

    /// <summary>Reads a time such as "2027-01-06 08:21:00" in Toronto, and returns it in UTC.</summary>
    public static DateTime ParseTime(string time) =>
        TorontoTime.ToUtc(DateTime.ParseExact(time, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken) where T : GoResponse
    {
        var response = await clients.CreateClient(ClientName).GetFromJsonAsync<T>(CreateUrl(path), Json, cancellationToken);
        // GO answers 200 even when it refuses the key, and gives the real result in the body.
        return response?.Metadata?.ErrorCode is "200" or "204"
            ? response
            : throw new InvalidDataException($"GO answered with code {response?.Metadata?.ErrorCode ?? "unknown"}.");
    }

    private Uri CreateUrl(string path) =>
        new(options.Value.BaseUrl, $"{path}?key={Uri.EscapeDataString(options.Value.ApiKey ?? "")}");

    private abstract record GoResponse
    {
        public GoMetadata? Metadata { get; init; }
    }

    private sealed record GoMetadata(string? ErrorCode);

    private sealed record ServiceAlerts(MessageList? Messages) : GoResponse;

    private sealed record MessageList(List<GoMessage>? Message);

    private sealed record Exceptions(List<GoException>? Trip) : GoResponse;

    private sealed record Timetable(List<Journey>? SchJourneys) : GoResponse;

    private sealed record Journey(List<Service>? Services);

    private sealed record Service(string StartTime, string EndTime, ServiceTrips? Trips);

    private sealed record ServiceTrips(List<ServiceTrip>? Trip);

    private sealed record ServiceTrip(string Number, string Line);
}

/// <param name="SubjectEnglish">A short title, such as "Elevator out of service".</param>
public sealed record GoMessage(
    string Code,
    string? PostedDateTime,
    string? SubjectEnglish,
    string? BodyEnglish,
    string? Category,
    string? SubCategory,
    List<GoCode>? Lines,
    List<GoCode>? Stops,
    List<GoTripNumber>? Trips);

public sealed record GoCode(string Code);

public sealed record GoTripNumber(string TripNumber);

/// <param name="TripName">Where the trip starts and ends, or empty for trains.</param>
/// <param name="IsCancelled">"1" or "0", as GO sends it. See <see cref="Cancelled"/>.</param>
/// <param name="Stop">The stops that are affected, or none if the whole trip is.</param>
public sealed record GoException(
    string TripNumber, string? TripName, string? IsCancelled, List<GoStopException>? Stop)
{
    [JsonIgnore]
    public bool Cancelled => IsCancelled == "1";
}

public sealed record GoStopException(string Code, string? Name, string? IsCancelled)
{
    [JsonIgnore]
    public bool Cancelled => IsCancelled == "1";
}

/// <param name="Line">Such as "LW", or a bus route's number.</param>
/// <param name="BoardAt">In UTC, like <paramref name="AlightAt"/>.</param>
public sealed record GoTimetableTrip(string Number, string Line, DateTime BoardAt, DateTime AlightAt);
