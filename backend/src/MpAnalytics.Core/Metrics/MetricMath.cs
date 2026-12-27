namespace MpAnalytics.Core.Metrics;

internal static class MetricMath
{
    public static decimal Round(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal? Percent(decimal numerator, decimal denominator)
        => denominator > 0m ? Round(numerator / denominator * 100m) : null;

    public static decimal? Divide(decimal numerator, decimal denominator)
        => denominator > 0m ? Round(numerator / denominator) : null;
}
