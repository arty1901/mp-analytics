using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Security;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Costs;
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
        IConfiguration configuration,
        bool isProduction = false)
    {
        services.AddOptions<SecurityOptions>()
            .Bind(configuration.GetSection(SecurityOptions.SectionName))
            .Validate(
                options => options.UsesKeyRing
                    ? !string.IsNullOrWhiteSpace(options.ActiveKeyId)
                        && options.KeyEncryptionKeys.ContainsKey(options.ActiveKeyId)
                    : AesGcmSecretProtector.IsValidKey(options.TokenEncryptionKey),
                "Security:TokenEncryptionKey must be a base64-encoded 32-byte key, or Security:ActiveKeyId must reference an entry in Security:KeyEncryptionKeys.")
            .Validate(
                options => !options.UsesKeyRing
                    || options.KeyEncryptionKeys.All(pair =>
                        KeyRingEncryptionKeyProvider.IsValidKeyId(pair.Key)
                        && AesGcmSecretProtector.IsValidKey(pair.Value)),
                "Security:KeyEncryptionKeys entries must have valid key ids (1-64 letters, digits, '_' or '-') and base64-encoded 32-byte keys.")
            .Validate(
                options => !isProduction
                    || options.ResolveKeys().Values.All(value =>
                        !SecretPlaceholderGuard.IsPlaceholder(value)),
                "Security:TokenEncryptionKey/Security:KeyEncryptionKeys must not be development placeholders in Production.")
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

        services.AddOptions<AssortmentOptions>()
            .Bind(configuration.GetSection(AssortmentOptions.SectionName))
            .Validate(
                options => options.AbcThresholdA > 0m
                    && options.AbcThresholdA < options.AbcThresholdB
                    && options.AbcThresholdB <= 100m,
                "Metrics:Assortment ABC thresholds must satisfy 0 < A < B <= 100.")
            .Validate(
                options => options.XyzThresholdX > 0m
                    && options.XyzThresholdX < options.XyzThresholdY,
                "Metrics:Assortment XYZ thresholds must satisfy 0 < X < Y.")
            .ValidateOnStart();

        services.AddSingleton<IKeyEncryptionKeyProvider, KeyRingEncryptionKeyProvider>();
        services.AddSingleton<IAccountCredentialProtector, EnvelopeCredentialProtector>();
        services.AddScoped<AccountCredentialMigrationService>();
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
        services.AddScoped<ICostImportRepository, CostImportRepository>();
        services.AddSingleton<ICostImportFileReader, CostImportFileReader>();
        services.AddScoped<CostImportService>();
        services.AddScoped<IMetricsRepository, MetricsRepository>();
        services.AddScoped<SummaryMetricsService>();
        services.AddScoped<VarianceAnalysisService>();
        services.AddScoped<AiRepository>();
        services.AddScoped<IAiUsageRepository>(sp => sp.GetRequiredService<AiRepository>());
        services.AddScoped<IAiMessageRepository>(sp => sp.GetRequiredService<AiRepository>());
        services.AddScoped<IAssortmentRepository, AssortmentRepository>();
        services.AddScoped<IStocksRepository, StocksRepository>();
        services.AddScoped<IAdsRepository, AdsRepository>();
        services.AddScoped(sp => new AssortmentMetricsService(
            sp.GetRequiredService<IAssortmentRepository>(),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AssortmentOptions>>().Value));
        services.AddScoped<StocksMetricsService>();
        services.AddScoped<AdsMetricsService>();
        services.AddScoped<AnalyticsRepository>();
        services.AddScoped<IFunnelRepository>(sp => sp.GetRequiredService<AnalyticsRepository>());
        services.AddScoped<IReviewsRepository>(sp => sp.GetRequiredService<AnalyticsRepository>());
        services.AddScoped<ISearchRepository>(sp => sp.GetRequiredService<AnalyticsRepository>());
        services.AddScoped<IFinanceRepository>(sp => sp.GetRequiredService<AnalyticsRepository>());
        services.AddScoped<ISuppliesRepository>(sp => sp.GetRequiredService<AnalyticsRepository>());
        services.AddScoped<IPricesRepository>(sp => sp.GetRequiredService<AnalyticsRepository>());
        services.AddScoped<FunnelMetricsService>();
        services.AddScoped<ReviewsMetricsService>();
        services.AddScoped<SearchMetricsService>();
        services.AddScoped<FinanceMetricsService>();
        services.AddScoped<SuppliesMetricsService>();
        services.AddScoped<PricesMetricsService>();
        services.AddScoped<IAlertRepository, AlertRepository>();
        services.AddScoped<AlertService>();
        services.AddSingleton<AlertCheckGate>();
        services.AddScoped<AlertCheckRunner>();
        services.AddScoped<IReviewInsightsRepository, ReviewInsightsRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<SyncUpsertStore>();

        services.AddWbIntegration(configuration, isProduction);
        services.AddOzonIntegration(configuration, isProduction);

        return services;
    }
}
