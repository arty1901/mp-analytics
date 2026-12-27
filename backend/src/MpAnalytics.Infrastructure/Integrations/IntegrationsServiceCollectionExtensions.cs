using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Integrations.Ozon;
using MpAnalytics.Infrastructure.Integrations.Wb;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Security;
using MpAnalytics.Infrastructure.Sync;

namespace MpAnalytics.Infrastructure.Integrations;

public static class IntegrationsServiceCollectionExtensions
{
    public static IServiceCollection AddIntegrations(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<SecurityOptions>()
            .Bind(configuration.GetSection(SecurityOptions.SectionName))
            .Validate(
                options => AesGcmSecretProtector.IsValidKey(options.TokenEncryptionKey),
                "Security:TokenEncryptionKey must be a base64-encoded 32-byte key.")
            .ValidateOnStart();

        services.AddOptions<SyncOptions>()
            .Bind(configuration.GetSection(SyncOptions.SectionName))
            .Validate(
                options => options.InitialBackfillDays is >= 1 and <= 365,
                "Sync:InitialBackfillDays must be between 1 and 365.")
            .Validate(
                options => options.OverlapMinutes >= 0,
                "Sync:OverlapMinutes must not be negative.")
            .Validate(
                options => options.RawRetentionDays >= 1,
                "Sync:RawRetentionDays must be positive.")
            .Validate(
                options => options.SnapshotRetentionDays >= 1,
                "Sync:SnapshotRetentionDays must be positive.")
            .Validate(
                options => options.Scheduling is not null
                    && !string.IsNullOrWhiteSpace(options.Scheduling.TimeZone)
                    && TimeZoneInfo.TryFindSystemTimeZoneById(
                        options.Scheduling.TimeZone,
                        out _),
                "Sync:Scheduling:TimeZone must be a known time zone.")
            .Validate(
                options => options.Scheduling is not null
                    && !string.IsNullOrWhiteSpace(options.Scheduling.FullSyncCron)
                    && !string.IsNullOrWhiteSpace(options.Scheduling.OrdersStocksCron)
                    && !string.IsNullOrWhiteSpace(options.Scheduling.RawCleanupCron),
                "Sync:Scheduling cron expressions must not be empty.")
            .ValidateOnStart();

        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<ISyncRunRepository, SyncRunRepository>();
        services.AddScoped<IRawPayloadRepository, RawPayloadRepository>();
        services.AddScoped<ISnapshotCleanupRepository, SnapshotCleanupRepository>();
        services.AddScoped<ISyncStatusService, SyncStatusService>();
        services.AddScoped<IProductLinkRepository, ProductLinkRepository>();
        services.AddScoped<ProductCatalogService>();
        services.AddScoped<ICostHistoryRepository, CostHistoryRepository>();
        services.AddScoped<CostHistoryService>();
        services.AddScoped<IMetricsRepository, MetricsRepository>();
        services.AddScoped<SummaryMetricsService>();
        services.AddScoped<SyncUpsertStore>();

        services.AddWbIntegration(configuration);
        services.AddOzonIntegration(configuration);

        return services;
    }
}
