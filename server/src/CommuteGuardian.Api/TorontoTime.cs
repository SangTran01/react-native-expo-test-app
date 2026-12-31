namespace CommuteGuardian.Api;

/// <summary>Commutes use Toronto local time, wherever the server runs.</summary>
public static class TorontoTime
{
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");

    public static DateTime GetTorontoNow(this TimeProvider clock) =>
        TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Zone).DateTime;

    public static DateTime ToUtc(DateTime time) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), Zone);

    public static DateTime FromUtc(DateTime time) => TimeZoneInfo.ConvertTimeFromUtc(time, Zone);
}
