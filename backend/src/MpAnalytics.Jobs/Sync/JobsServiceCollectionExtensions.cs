using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;
using MpAnalytics.Jobs.Alerts;
using MpAnalytics.Jobs.Reports;
using MpAnalytics.Jobs.Workspaces;
using Quartz;

namespace MpAnalytics.Jobs.Sync;

public static class JobsServiceCollectionExtensions
{
    public static IServiceCollection AddSyncJobs(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<SyncOptions>()
            .Bind(configuration.GetSection(SyncOptions.SectionName));
        services.AddOptions<ReportOptions>()
            .Bind(configuration.GetSection(ReportOptions.SectionName));
        services.AddOptions<AlertsOptions>()
            .Bind(configuration.GetSection(AlertsOptions.SectionName));

        services.AddQuartz();
        services.AddTransient<WbFullSyncJob>();
        services.AddTransient<WbOrdersStocksSyncJob>();
        services.AddTransient<OzonFullSyncJob>();
        services.AddTransient<OzonOrdersStocksSyncJob>();
        services.AddTransient<RawPayloadCleanupJob>();
        services.AddTransient<DailyDigestJob>();
        services.AddTransient<WeeklyReportJob>();
        services.AddTransient<ReportCleanupJob>();
        services.AddTransient<AlertCheckJob>();
        services.AddTransient<WorkspaceDeletionJob>();
        services.AddSingleton<IHostedService, SyncSchedulerHostedService>();

        return services;
    }
}
