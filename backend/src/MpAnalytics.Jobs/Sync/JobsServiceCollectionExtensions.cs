using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MpAnalytics.Core.Sync;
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

        services.AddQuartz();
        services.AddTransient<WbFullSyncJob>();
        services.AddTransient<WbOrdersStocksSyncJob>();
        services.AddTransient<OzonFullSyncJob>();
        services.AddTransient<OzonOrdersStocksSyncJob>();
        services.AddTransient<RawPayloadCleanupJob>();
        services.AddSingleton<IHostedService, SyncSchedulerHostedService>();

        return services;
    }
}
