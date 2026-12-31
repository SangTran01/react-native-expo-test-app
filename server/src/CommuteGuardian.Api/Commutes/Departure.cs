namespace CommuteGuardian.Api.Commutes;

/// <summary>A trip that people said they left for, and what is known about the streetcar, bus or train they are waiting for.</summary>
public sealed class Departure
{
    /// <summary>The day of the trip, in Toronto.</summary>
    public required DateOnly Date { get; init; }

    public required DateTime LeftAt { get; init; }

    /// <summary>When the trip should end, in Toronto. Null if it isn't known.</summary>
    public TimeOnly? ArriveAt { get; set; }

    /// <summary>The trip ID of the vehicle they are waiting for. Null until one is known.</summary>
    public string? TripId { get; set; }

    /// <summary>When that vehicle was last expected at the first stop.</summary>
    public DateTime? DueAt { get; set; }

    /// <summary>Whether that vehicle has come, so that they are most likely on it.</summary>
    public bool HasBoarded { get; set; }

    /// <summary>When people think that the vehicle comes.</summary>
    public DateTime? ToldDueAt { get; set; }

    /// <summary>When people think that the trip ends.</summary>
    public DateTime? ToldArriveAt { get; set; }

    /// <summary>Since when these times have been wrong, to see whether that lasts. Null if they are still right.</summary>
    public DateTime? WrongSince { get; set; }
}
