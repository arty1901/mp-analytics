using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Infrastructure.Reports;

public static class ReportingServiceCollectionExtensions
{
    public static IServiceCollection AddReporting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<ReportOptions>()
            .Bind(configuration.GetSection(ReportOptions.SectionName))
            .Validate(
                options => options.RetentionDays >= 1,
                "Reports:RetentionDays must be positive.")
            .Validate(
                options => options.MaxPeriodDays is >= 1 and <= MetricsLimits.MaxPeriodDays,
                "Reports:MaxPeriodDays must be between 1 and 366.")
            .Validate(
                options => options.DownloadUrlTtlMinutes is >= 1 and <= 5,
                "Reports:DownloadUrlTtlMinutes must be between 1 and 5.")
            .Validate(
                options => options.BotMaxFileBytes is > 0 and <= 50L * 1024 * 1024,
                "Reports:BotMaxFileBytes must be between 1 byte and 50 MB.")
            .Validate(
                options => options.Scheduling is not null
                    && !string.IsNullOrWhiteSpace(options.Scheduling.DailyDigestCron)
                    && !string.IsNullOrWhiteSpace(options.Scheduling.WeeklyReportCron)
                    && !string.IsNullOrWhiteSpace(options.Scheduling.ReportCleanupCron),
                "Reports:Scheduling cron expressions must not be empty.")
            .ValidateOnStart();

        services.AddSingleton<IReportExporter, XlsxReportExporter>();
        services.AddScoped<IReportJobRepository, ReportJobRepository>();
        services.AddScoped(sp => new ReportService(
            sp.GetRequiredService<IReportJobRepository>(),
            sp.GetRequiredService<IFileStorage>(),
            sp.GetRequiredService<IReportJobEnqueuer>(),
            sp.GetRequiredService<IOptions<ReportOptions>>().Value,
            sp.GetRequiredService<TimeProvider>()));
        services.AddScoped(sp => new ReportProcessor(
            sp.GetRequiredService<IReportJobRepository>(),
            sp.GetRequiredService<SummaryMetricsService>(),
            sp.GetRequiredService<AssortmentMetricsService>(),
            sp.GetRequiredService<StocksMetricsService>(),
            sp.GetRequiredService<AdsMetricsService>(),
            sp.GetRequiredService<FunnelMetricsService>(),
            sp.GetRequiredService<ReviewsMetricsService>(),
            sp.GetRequiredService<SearchMetricsService>(),
            sp.GetRequiredService<FinanceMetricsService>(),
            sp.GetRequiredService<SuppliesMetricsService>(),
            sp.GetRequiredService<PricesMetricsService>(),
            sp.GetRequiredService<IReportExporter>(),
            sp.GetRequiredService<IFileStorage>(),
            sp.GetRequiredService<IOptions<ReportOptions>>().Value,
            sp.GetRequiredService<TimeProvider>()));
        services.AddScoped(sp => new ReportCleanupService(
            sp.GetRequiredService<IReportJobRepository>(),
            sp.GetRequiredService<IFileStorage>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddScoped(sp => new TelegramDigestService(
            sp.GetRequiredService<IAllowlistRepository>(),
            sp.GetRequiredService<SummaryMetricsService>(),
            sp.GetRequiredService<ReportService>(),
            sp.GetRequiredService<IWeeklyInsightsGenerator>(),
            sp.GetRequiredService<ITelegramMessenger>(),
            sp.GetRequiredService<IWorkspaceContext>(),
            sp.GetRequiredService<TimeProvider>()));

        return services;
    }
}
