namespace MpAnalytics.Core.Reports;

public sealed class ReportOptions
{
    public const string SectionName = "Reports";

    public int RetentionDays { get; set; } = 30;

    public int MaxPeriodDays { get; set; } = 366;

    public int DownloadUrlTtlHours { get; set; } = 24;

    public long BotMaxFileBytes { get; set; } = 20L * 1024 * 1024;

    public ReportSchedulingOptions Scheduling { get; set; } = new();
}

public sealed class ReportSchedulingOptions
{
    public string DailyDigestCron { get; set; } = "0 0 9 * * ?";

    public string WeeklyReportCron { get; set; } = "0 0 9 ? * 2";

    public string ReportCleanupCron { get; set; } = "0 45 3 * * ?";
}
