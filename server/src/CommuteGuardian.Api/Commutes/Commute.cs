namespace CommuteGuardian.Api.Commutes;

/// <summary>A trip that one device wants watched.</summary>
public sealed class Commute
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Hash of the owning device's secret. The secret itself is never stored.</summary>
    public required string DeviceHash { get; init; }

    public required string Name { get; set; }

    /// <summary>IDs from <see cref="LineCatalog"/>.</summary>
    public required List<string> Lines { get; set; }

    /// <summary>1 is Monday and 7 is Sunday.</summary>
    public required List<int> Days { get; set; }

    /// <summary>Toronto local time, as is <see cref="LeaveUntil"/>.</summary>
    public required TimeOnly LeaveFrom { get; set; }

    public required TimeOnly LeaveUntil { get; set; }

    public required bool Enabled { get; set; }

    public required DateTime CreatedAt { get; init; }
}
