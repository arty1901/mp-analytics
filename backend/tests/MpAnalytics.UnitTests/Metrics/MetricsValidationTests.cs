using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class MetricsValidationTests
{
    [Theory]
    [InlineData("2026-12-27", 2026, 12, 27)]
    [InlineData(" 2026-01-05 ", 2026, 1, 5)]
    public void TryParseDate_AcceptsIsoDate(string value, int year, int month, int day)
    {
        var parsed = MetricsValidation.TryParseDate(value, out var date);

        Assert.True(parsed);
        Assert.Equal(new DateOnly(year, month, day), date);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("27.12.2026")]
    [InlineData("2026-13-01")]
    [InlineData("2026-12-27T00:00:00")]
    public void TryParseDate_RejectsInvalidValues(string? value)
    {
        Assert.False(MetricsValidation.TryParseDate(value, out _));
    }

    [Fact]
    public void ValidatePeriod_AcceptsInclusiveRangeUpToMaxDays()
    {
        var from = new DateOnly(2025, 1, 1);
        var to = from.AddDays(MetricsLimits.MaxPeriodDays - 1);

        var result = MetricsValidation.ValidatePeriod(from, to);

        Assert.Null(result);
    }

    [Fact]
    public void ValidatePeriod_RejectsDatesOutsideSupportedRange()
    {
        Assert.Equal(
            "Некорректный период",
            MetricsValidation.ValidatePeriod(
                MetricsValidation.MinSupportedDate.AddDays(-1),
                MetricsValidation.MinSupportedDate));
        Assert.Equal(
            "Некорректный период",
            MetricsValidation.ValidatePeriod(
                MetricsValidation.MaxSupportedDate,
                MetricsValidation.MaxSupportedDate.AddDays(1)));
        Assert.Null(MetricsValidation.ValidatePeriod(
            MetricsValidation.MinSupportedDate,
            MetricsValidation.MinSupportedDate));
        Assert.Null(MetricsValidation.ValidatePeriod(
            MetricsValidation.MaxSupportedDate,
            MetricsValidation.MaxSupportedDate));
    }

    [Fact]
    public void ValidatePeriod_RejectsInvertedAndTooLongRanges()
    {
        Assert.Equal(
            "Некорректный период",
            MetricsValidation.ValidatePeriod(new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 1)));
        Assert.Equal(
            "Слишком большой период",
            MetricsValidation.ValidatePeriod(
                new DateOnly(2025, 1, 1),
                new DateOnly(2025, 1, 1).AddDays(MetricsLimits.MaxPeriodDays)));
        Assert.Null(MetricsValidation.ValidatePeriod(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1)));
    }
}
