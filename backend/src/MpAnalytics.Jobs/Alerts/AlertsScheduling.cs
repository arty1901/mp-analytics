using MpAnalytics.Core.Alerts;
using Quartz;

namespace MpAnalytics.Jobs.Alerts;

public static class AlertsScheduling
{
    public static void Validate(AlertsSchedulingOptions options, string timeZoneId)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
        {
            throw new InvalidOperationException(
                $"Sync:Scheduling:TimeZone '{timeZoneId}' is not a known time zone.");
        }

        ValidateCron(options.Cron);
    }

    public static CronExpression CreateCronExpression(string cron, string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(cron) || !CronExpression.IsValidExpression(cron))
        {
            throw new InvalidOperationException($"Alerts:Scheduling cron '{cron}' is invalid.");
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var timeZone))
        {
            throw new InvalidOperationException(
                $"Sync:Scheduling:TimeZone '{timeZoneId}' is not a known time zone.");
        }

        return new CronExpression(cron) { TimeZone = timeZone };
    }

    private static void ValidateCron(string cron)
    {
        if (string.IsNullOrWhiteSpace(cron) || !CronExpression.IsValidExpression(cron))
        {
            throw new InvalidOperationException(
                "Alerts:Scheduling:Cron has an invalid cron expression.");
        }
    }
}
