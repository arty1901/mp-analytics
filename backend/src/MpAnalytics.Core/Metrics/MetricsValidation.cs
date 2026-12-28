using System.Globalization;

namespace MpAnalytics.Core.Metrics;

public static class MetricsValidation
{
    public const string DateFormat = "yyyy-MM-dd";
    public static readonly DateOnly MinSupportedDate = new(2000, 1, 1);
    public static readonly DateOnly MaxSupportedDate = new(2100, 12, 31);

    public static bool TryParseDate(string? value, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return DateOnly.TryParseExact(
            value.Trim(),
            DateFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);
    }

    public static string? ValidatePeriod(
        DateOnly from,
        DateOnly to,
        int maxPeriodDays = MetricsLimits.MaxPeriodDays)
    {
        if (from > to
            || from < MinSupportedDate
            || to > MaxSupportedDate)
        {
            return "Некорректный период";
        }

        var days = to.DayNumber - from.DayNumber + 1;
        return days > maxPeriodDays ? "Слишком большой период" : null;
    }
}
