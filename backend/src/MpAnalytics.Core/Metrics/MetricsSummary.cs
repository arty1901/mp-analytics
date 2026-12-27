using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public sealed record MarketplaceMetrics(Marketplace Marketplace, PnlMetrics Metrics);

public sealed record DailyMetricsPoint(
    DateOnly Date,
    decimal GmvOrdered,
    decimal GmvBought,
    int Orders,
    int Buyouts,
    int Cancellations,
    int Returns,
    int UnitsOrdered,
    int UnitsBought,
    decimal Cogs,
    decimal GrossProfit,
    decimal? GrossMarginPercent,
    int UnitsWithoutCost);

public sealed record SkuMetricsRow(
    Guid ProductId,
    Marketplace Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    PnlMetrics Metrics);

public sealed record CategoryMetricsRow(string Category, PnlMetrics Metrics);

public sealed record SummaryMetricsResult(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    PnlMetrics Current,
    PnlMetrics Previous,
    IReadOnlyList<MarketplaceMetrics> ByMarketplace,
    IReadOnlyList<DailyMetricsPoint> Series,
    IReadOnlyList<SkuMetricsRow> BySku,
    IReadOnlyList<CategoryMetricsRow> ByCategory);
