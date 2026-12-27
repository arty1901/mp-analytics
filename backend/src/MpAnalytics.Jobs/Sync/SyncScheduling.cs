using MpAnalytics.Core.Sync;
using Quartz;

namespace MpAnalytics.Jobs.Sync;

public static class SyncScheduling
{
    public static void Validate(SyncSchedulingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(options.TimeZone, out _))
        {
            throw new InvalidOperationException(
                $"Sync:Scheduling:TimeZone '{options.TimeZone}' is not a known time zone.");
        }

        ValidateCron(options.FullSyncCron, nameof(options.FullSyncCron));
        ValidateCron(options.OrdersStocksCron, nameof(options.OrdersStocksCron));
        ValidateCron(options.RawCleanupCron, nameof(options.RawCleanupCron));
    }

    public static CronExpression CreateCronExpression(string cron, string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(cron) || !CronExpression.IsValidExpression(cron))
        {
            throw new InvalidOperationException($"Sync:Scheduling cron '{cron}' is invalid.");
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var timeZone))
        {
            throw new InvalidOperationException(
                $"Sync:Scheduling:TimeZone '{timeZoneId}' is not a known time zone.");
        }

        return new CronExpression(cron) { TimeZone = timeZone };
    }

    private static void ValidateCron(string cron, string optionName)
    {
        if (string.IsNullOrWhiteSpace(cron) || !CronExpression.IsValidExpression(cron))
        {
            throw new InvalidOperationException(
                $"Sync:Scheduling:{optionName} has an invalid cron expression.");
        }
    }
}
