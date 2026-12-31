namespace CommuteGuardian.Api.Notifications;

/// <summary>A notification that Expo accepted, and the problems it told the commuter about.</summary>
public sealed class SentNotification
{
    public int Id { get; init; }

    public required Guid CommuteId { get; init; }

    /// <summary>The day of the commute, in Toronto.</summary>
    public required DateOnly TravelDate { get; init; }

    /// <summary>When the commute was due to start. Null for notifications sent before this was recorded.</summary>
    public required TimeOnly? LeaveFrom { get; init; }

    public required DateTime SentAt { get; init; }

    /// <summary>Whether it was the reminder to leave, or changed the time that one gave.</summary>
    public bool IsReminder { get; init; }

    /// <summary>The time to leave that it gave, or null if it gave none.</summary>
    public DateTime? LeaveAt { get; init; }

    /// <summary>When it said the trip should end, or null if that was the time people chose.</summary>
    public DateTime? ArriveAt { get; init; }

    /// <summary>Since when these times have been wrong, to see whether that lasts. Null if they are still right.</summary>
    public DateTime? MovedSince { get; set; }

    public required string Title { get; init; }

    public required string Body { get; init; }

    public required List<NotifiedProblem> Problems { get; init; }

    /// <summary>Expo's ID for looking up whether Apple or Google took the notification.</summary>
    public required string? TicketId { get; init; }

    public DateTime? ReceiptCheckedAt { get; set; }
}

public sealed class NotifiedProblem
{
    public required int AlertId { get; init; }

    public required string LineId { get; init; }

    public required string Summary { get; init; }

    /// <summary>Higher is worse. See <see cref="Reports.LineProblem"/>.</summary>
    public required int Severity { get; init; }
}
