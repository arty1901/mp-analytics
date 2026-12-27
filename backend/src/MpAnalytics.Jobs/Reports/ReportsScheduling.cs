using MpAnalytics.Core.Reports;
using Quartz;

namespace MpAnalytics.Jobs.Reports;

public static class ReportsScheduling
{
    public static void Validate(ReportSchedulingOptions options, string timeZoneId)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
        {
            throw new InvalidOperationException(
                $"Sync:Scheduling:TimeZone '{timeZoneId}' is not a known time zone.");
        }

        ValidateCron(options.DailyDigestCron, nameof(options.DailyDigestCron));
        ValidateCron(options.WeeklyReportCron, nameof(options.WeeklyReportCron));
        ValidateCron(options.ReportCleanupCron, nameof(options.ReportCleanupCron));
    }

    public static CronExpression CreateCronExpression(string cron, string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(cron) || !CronExpression.IsValidExpression(cron))
        {
            throw new InvalidOperationException($"Reports:Scheduling cron '{cron}' is invalid.");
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
                $"Reports:Scheduling:{optionName} has an invalid cron expression.");
        }
    }
}
