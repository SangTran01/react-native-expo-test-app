namespace CommuteGuardian.Api.Commutes;

/// <summary>A trip that one device wants watched.</summary>
public sealed class Commute
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Hash of the owning device's secret. The secret itself is never stored.</summary>
    public required string DeviceHash { get; init; }

    public required string Name { get; set; }

    public required List<CommuteLine> Lines { get; set; }

    /// <summary>1 is Monday and 7 is Sunday.</summary>
    public required List<int> Days { get; set; }

    /// <summary>Toronto local time, as is <see cref="LeaveUntil"/>.</summary>
    public required TimeOnly LeaveFrom { get; set; }

    public required TimeOnly LeaveUntil { get; set; }

    /// <summary>Set if the trip was planned to arrive by a certain time. <see cref="LeaveFrom"/> is then the usual time to leave.</summary>
    public ArrivalPlan? Arrival { get; set; }

    /// <summary>How long before leaving to send a reminder, or null to hear only about problems.</summary>
    public int? RemindMinutes { get; set; }

    public required bool Enabled { get; set; }

    /// <summary>The last trip that people said they left for.</summary>
    public Departure? Departure { get; set; }

    public required DateTime CreatedAt { get; init; }

    // In 2,700 recorded TTC problems, most were over within 30 minutes.
    // Warning earlier than this mostly adds alerts that no longer matter on departure.
    private static readonly TimeSpan WatchBefore = TimeSpan.FromMinutes(30);

    /// <summary>When the trip is over, or the latest time to leave if it isn't known how long the trip takes.</summary>
    public TimeOnly EndsAt => Arrival?.ArriveBy ?? LeaveUntil;

    /// <summary>Returns the day of the trip that people are leaving for or about to, or null if there is none.</summary>
    /// <param name="untilArrival">Whether to include a trip that people should have left for already.</param>
    public DateOnly? GetTravelDate(DateTime localNow, bool untilArrival = false)
    {
        var isUntilEnd = untilArrival || EndsAt < LeaveUntil;

        // A trip just after midnight is watched from the day before.
        var today = DateOnly.FromDateTime(localNow);
        foreach (var date in new[] { today, today.AddDays(1) })
        {
            var weekday = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
            if (Days.Contains(weekday)
                && localNow >= date.ToDateTime(LeaveFrom) - WatchBefore
                && localNow <= date.ToDateTime(isUntilEnd ? GetEndsAt(date) : LeaveUntil))
            {
                return date;
            }
        }

        return null;
    }

    /// <summary>Whether people said that they left for the trip on this day.</summary>
    public bool HasLeft(DateOnly date) => Departure?.Date == date;

    /// <summary>Returns when the trip on this day is over, which is later if people left too late to be on time.</summary>
    public TimeOnly GetEndsAt(DateOnly date) => HasLeft(date) && Departure?.ArriveAt is { } arriveAt && arriveAt > EndsAt ? arriveAt : EndsAt;

    /// <summary>Returns the lines still to be used on a trip. Only the end of the first one can be worked out.</summary>
    public IEnumerable<CommuteLine> GetLinesAhead(DateOnly date, DateTime localNow)
    {
        var isPastFirst = Arrival is { } plan
            && localNow > date.ToDateTime(LeaveUntil)
            && localNow > date.ToDateTime(GetEndsAt(date)).AddMinutes(-plan.RestMinutes);
        return isPastFirst ? Lines.Skip(1) : Lines;
    }
}
