using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;
using MpAnalytics.Jobs.Alerts;
using MpAnalytics.Jobs.Reports;
using MpAnalytics.Jobs.Workspaces;
using Quartz;

namespace MpAnalytics.Jobs.Sync;

public sealed partial class SyncSchedulerHostedService(
    IServiceProvider services,
    IOptions<SyncOptions> syncOptions,
    IOptions<ReportOptions> reportOptions,
    IOptions<AlertsOptions> alertsOptions,
    ILogger<SyncSchedulerHostedService> logger) : IHostedService
{
    private const string WbFullSyncJobKey = "wb-full-sync";
    private const string WbOrdersStocksSyncJobKey = "wb-orders-stocks-sync";
    private const string OzonFullSyncJobKey = "ozon-full-sync";
    private const string OzonOrdersStocksSyncJobKey = "ozon-orders-stocks-sync";
    private const string RawPayloadCleanupJobKey = "raw-payload-cleanup";
    private const string DailyDigestJobKey = "daily-digest";
    private const string WeeklyReportJobKey = "weekly-report";
    private const string ReportCleanupJobKey = "report-cleanup";
    private const string AlertCheckJobKey = "alert-check";
    private const string WorkspaceDeletionJobKey = "workspace-deletion";

    private IScheduler? scheduler;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var scheduling = syncOptions.Value.Scheduling;
        if (!scheduling.Enabled)
        {
            return;
        }

        SyncScheduling.Validate(scheduling);
        var reportScheduling = reportOptions.Value.Scheduling;
        ReportsScheduling.Validate(reportScheduling, scheduling.TimeZone);
        var alertScheduling = alertsOptions.Value.Scheduling;
        if (alertScheduling.Enabled)
        {
            AlertsScheduling.Validate(alertScheduling, scheduling.TimeZone);
        }

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(scheduling.TimeZone);
        var schedulerFactory = services.GetRequiredService<ISchedulerFactory>();
        scheduler = await schedulerFactory.GetScheduler(cancellationToken);

        await ScheduleJobAsync<WbFullSyncJob>(
            WbFullSyncJobKey,
            scheduling.FullSyncCron,
            timeZone,
            cancellationToken);
        await ScheduleJobAsync<WbOrdersStocksSyncJob>(
            WbOrdersStocksSyncJobKey,
            scheduling.OrdersStocksCron,
            timeZone,
            cancellationToken);
        await ScheduleJobAsync<OzonFullSyncJob>(
            OzonFullSyncJobKey,
            scheduling.FullSyncCron,
            timeZone,
            cancellationToken);
        await ScheduleJobAsync<OzonOrdersStocksSyncJob>(
            OzonOrdersStocksSyncJobKey,
            scheduling.OrdersStocksCron,
            timeZone,
            cancellationToken);
        await ScheduleJobAsync<RawPayloadCleanupJob>(
            RawPayloadCleanupJobKey,
            scheduling.RawCleanupCron,
            timeZone,
            cancellationToken);
        await ScheduleJobAsync<DailyDigestJob>(
            DailyDigestJobKey,
            reportScheduling.DailyDigestCron,
            timeZone,
            cancellationToken);
        await ScheduleJobAsync<WeeklyReportJob>(
            WeeklyReportJobKey,
            reportScheduling.WeeklyReportCron,
            timeZone,
            cancellationToken);
        await ScheduleJobAsync<ReportCleanupJob>(
            ReportCleanupJobKey,
            reportScheduling.ReportCleanupCron,
            timeZone,
            cancellationToken);
        if (alertScheduling.Enabled)
        {
            await ScheduleJobAsync<AlertCheckJob>(
                AlertCheckJobKey,
                alertScheduling.Cron,
                timeZone,
                cancellationToken);
        }

        var workspaceDeletionJob = JobBuilder.Create<WorkspaceDeletionJob>()
            .WithIdentity(WorkspaceDeletionJobKey)
            .Build();
        var now = DateTimeOffset.UtcNow;
        var workspaceDeletionTrigger = TriggerBuilder.Create()
            .WithIdentity($"{WorkspaceDeletionJobKey}-trigger")
            .ForJob(workspaceDeletionJob)
            .StartAt(now.AddMinutes(1))
            .WithSimpleSchedule(schedule => schedule
                .WithIntervalInMinutes(1)
                .RepeatForever())
            .Build();
        await scheduler.ScheduleJob(
            workspaceDeletionJob,
            workspaceDeletionTrigger,
            cancellationToken);

        await scheduler.Start(cancellationToken);
        LogSchedulerStarted(logger, scheduling.TimeZone);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (scheduler is null)
        {
            return;
        }

        await scheduler.Shutdown(waitForJobsToComplete: true, cancellationToken);
    }

    private async Task ScheduleJobAsync<TJob>(
        string key,
        string cron,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken)
        where TJob : IJob
    {
        var job = JobBuilder.Create<TJob>()
            .WithIdentity(key)
            .Build();
        var trigger = TriggerBuilder.Create()
            .WithIdentity($"{key}-trigger")
            .ForJob(job)
            .WithCronSchedule(cron, schedule => schedule.InTimeZone(timeZone))
            .Build();
        await scheduler!.ScheduleJob(job, trigger, cancellationToken);
    }

    [LoggerMessage(EventId = 2045, Level = LogLevel.Information,
        Message = "Sync scheduler started with time zone {TimeZone}")]
    private static partial void LogSchedulerStarted(ILogger logger, string timeZone);
}
