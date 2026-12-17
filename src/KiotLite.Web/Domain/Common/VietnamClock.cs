namespace KiotLite.Web.Domain.Common;

/// <summary>
/// Vietnam timezone helper (Asia/Ho_Chi_Minh) for atomic document sequence dates and UI display.
/// </summary>
public static class VietnamClock
{
    public static readonly TimeZoneInfo TimeZone = ResolveTimeZone();

    private static TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
        }
    }

    public static DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public static DateTimeOffset NowVietnam => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZone);

    public static DateOnly TodayDate() => DateOnly.FromDateTime(NowVietnam.DateTime);

    public static DateTimeOffset ToVietnamTime(DateTimeOffset utcTimestamp) =>
        TimeZoneInfo.ConvertTime(utcTimestamp, TimeZone);

    public static DateOnly ToVietnamDateOnly(DateTimeOffset utcTimestamp) =>
        DateOnly.FromDateTime(ToVietnamTime(utcTimestamp).DateTime);

    public static string FormatDateTime(DateTimeOffset utcTimestamp) =>
        ToVietnamTime(utcTimestamp).ToString("dd/MM/yyyy HH:mm");

    public static DateTimeOffset ToUtcDayStart(DateOnly date)
    {
        var localDt = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var offset = TimeZone.GetUtcOffset(localDt);
        return new DateTimeOffset(localDt, offset).ToUniversalTime();
    }

    /// <summary>
    /// Converts a Vietnam calendar date into a UTC DateTimeOffset (preserving current VN time of day if today,
    /// otherwise midday VN time so date-range queries in VN timezone match unambiguously).
    /// </summary>
    public static DateTimeOffset ToUtcDateTimestamp(DateOnly date)
    {
        var nowVn = NowVietnam;
        var time = date == DateOnly.FromDateTime(nowVn.DateTime)
            ? nowVn.TimeOfDay
            : new TimeSpan(12, 0, 0);
        var localDt = date.ToDateTime(TimeOnly.FromTimeSpan(time), DateTimeKind.Unspecified);
        var offset = TimeZone.GetUtcOffset(localDt);
        return new DateTimeOffset(localDt, offset).ToUniversalTime();
    }
}
