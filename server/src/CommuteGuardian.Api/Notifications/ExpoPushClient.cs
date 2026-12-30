using System.Text.Json.Serialization;

namespace CommuteGuardian.Api.Notifications;

public sealed class ExpoPushOptions
{
    public required Uri BaseUrl { get; init; }

    /// <summary>Needed only if enhanced push security is turned on for the Expo account.</summary>
    public string? AccessToken { get; init; }
}

/// <param name="Subtitle">Shown under the title on iPhones. Android leaves it out.</param>
/// <param name="Ttl">How many seconds to keep trying if the phone can't be reached.</param>
/// <param name="CollapseId">A later notification with the same ID replaces this one on the phone.</param>
public sealed record PushMessage(
    string To,
    string Title,
    string Body,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Subtitle = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Ttl = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CollapseId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Data = null)
{
    public string Sound => "default";
}

/// <summary>Expo's answer about one notification: a ticket when it is accepted, or a receipt once it is passed on.</summary>
public sealed record PushResult(string Status, string? Id, string? Message, PushErrorDetails? Details)
{
    public bool IsOk => Status == "ok";

    /// <summary>The app was removed or its notifications were turned off, so its token must not be used again.</summary>
    public bool IsUnregistered => Details?.Error == "DeviceNotRegistered";
}

public sealed record PushErrorDetails(string? Error);

/// <summary>Sends notifications through Expo's push service, which passes them to Apple and Google.</summary>
public sealed class ExpoPushClient(HttpClient http)
{
    public const int MaxReceipts = 1000;

    public async Task<PushResult> SendAsync(PushMessage message, CancellationToken cancellationToken) =>
        await PostAsync<PushResult>("send", message, cancellationToken);

    /// <summary>Returns receipts by ticket ID, leaving out any that aren't ready.</summary>
    public async Task<Dictionary<string, PushResult>> GetReceiptsAsync(
        IReadOnlyCollection<string> ticketIds, CancellationToken cancellationToken) =>
        await PostAsync<Dictionary<string, PushResult>>("getReceipts", new { ids = ticketIds }, cancellationToken);

    private async Task<T> PostAsync<T>(string path, object body, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(path, body, cancellationToken);
        response.EnsureSuccessStatusCode();
        var envelope = await response.Content.ReadFromJsonAsync<Envelope<T>>(cancellationToken);
        return envelope is { Data: { } data } ? data : throw new HttpRequestException("Expo's answer had no data.");
    }

    private sealed record Envelope<T>(T? Data);
}
