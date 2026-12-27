namespace MpAnalytics.Core.Metrics;

public static class MoscowTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(3);

    public static DateOnly ToDate(DateTimeOffset value)
        => DateOnly.FromDateTime(value.ToOffset(Offset).DateTime);

    public static DateOnly Today(DateTimeOffset utcNow)
        => ToDate(utcNow);

    public static DateTimeOffset DayStartUtc(DateOnly day)
        => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), Offset).ToUniversalTime();

    public static DateTimeOffset DayEndUtcExclusive(DateOnly day)
        => DayStartUtc(day.AddDays(1));
}
