using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class MoscowTimeTests
{
    [Theory]
    [InlineData("2026-12-27T20:59:59Z", 2026, 12, 27)]
    [InlineData("2026-12-27T21:00:00Z", 2026, 12, 28)]
    [InlineData("2026-12-27T22:30:00Z", 2026, 12, 28)]
    [InlineData("2026-12-27T10:00:00Z", 2026, 12, 27)]
    public void ToDate_ConvertsUtcInstantToMoscowCalendarDay(
        string utc,
        int year,
        int month,
        int day)
    {
        var value = DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(new DateOnly(year, month, day), MoscowTime.ToDate(value));
    }

    [Fact]
    public void DayBoundaries_AreMidnightMoscowInUtc()
    {
        var day = new DateOnly(2026, 12, 28);

        Assert.Equal(
            new DateTimeOffset(2026, 12, 27, 21, 0, 0, TimeSpan.Zero),
            MoscowTime.DayStartUtc(day));
        Assert.Equal(
            new DateTimeOffset(2026, 12, 28, 21, 0, 0, TimeSpan.Zero),
            MoscowTime.DayEndUtcExclusive(day));
        Assert.Equal(TimeSpan.FromHours(3), MoscowTime.Offset);
    }

    [Fact]
    public void Today_UsesMoscowDay()
    {
        var lateUtc = new DateTimeOffset(2026, 12, 27, 22, 30, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 12, 28), MoscowTime.Today(lateUtc));
    }
}
