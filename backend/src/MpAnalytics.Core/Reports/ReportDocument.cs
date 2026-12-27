using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Reports;

public sealed record ReportFilters(
    string? Category,
    string? Sku,
    string? Warehouse,
    string? Campaign);

public sealed record ReportDocument(
    string Type,
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    ReportFilters Filters,
    DateTimeOffset GeneratedAt,
    SummaryMetricsResult? Summary,
    AssortmentMetricsResult? Assortment,
    StocksMetricsResult? Stocks,
    AdsMetricsResult? Ads,
    FunnelMetricsResult? Funnel = null,
    ReviewsMetricsResult? Reviews = null,
    SearchMetricsResult? Search = null,
    FinanceMetricsResult? Finance = null,
    SuppliesMetricsResult? Supplies = null,
    PricesMetricsResult? Prices = null);
