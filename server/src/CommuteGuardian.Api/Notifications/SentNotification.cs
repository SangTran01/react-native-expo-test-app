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

    /// <summary>Whether it said when to leave. Each trip gets one of these at most.</summary>
    public bool IsReminder { get; init; }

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

    /// <summary>Higher is worse. See <see cref="Reports.AlertRules.GetSeverity"/>.</summary>
    public required int Severity { get; init; }
}
