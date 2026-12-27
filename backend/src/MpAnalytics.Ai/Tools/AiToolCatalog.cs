using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Ai.Tools;

internal sealed record AiSessionContext(
    Guid UserId,
    long? NotifyChatId,
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace);

public sealed class AiToolCatalog(
    SummaryMetricsService summaryMetricsService,
    StocksMetricsService stocksMetricsService,
    AdsMetricsService adsMetricsService,
    VarianceAnalysisService varianceAnalysisService,
    ReviewInsightsService reviewInsightsService,
    ReportService reportService,
    TimeProvider timeProvider)
{
    internal AiToolSession CreateSession(AiSessionContext context)
        => new(
            summaryMetricsService,
            stocksMetricsService,
            adsMetricsService,
            varianceAnalysisService,
            reviewInsightsService,
            reportService,
            timeProvider,
            context);
}
