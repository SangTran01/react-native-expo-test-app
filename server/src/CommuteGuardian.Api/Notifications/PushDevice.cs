namespace CommuteGuardian.Api.Notifications;

/// <summary>Where to send one device's notifications.</summary>
public sealed class PushDevice
{
    public required string DeviceHash { get; init; }

    /// <summary>Looks like "ExponentPushToken[...]".</summary>
    public required string PushToken { get; set; }

    public required DateTime UpdatedAt { get; set; }
}
