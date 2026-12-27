namespace MpAnalytics.Contracts.Dashboard;

public sealed record PnlMetricsResponse(
    decimal GmvOrdered,
    decimal GmvBought,
    int Orders,
    int Buyouts,
    int Cancellations,
    int Returns,
    int UnitsOrdered,
    int UnitsBought,
    decimal AverageCheck,
    decimal Cogs,
    decimal GrossProfit,
    decimal? GrossMarginPercent,
    int UnitsWithoutCost,
    bool CogsComplete);

public sealed record MarketplaceMetricsResponse(string Marketplace, PnlMetricsResponse Metrics);

public sealed record DailyMetricsResponse(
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

public sealed record SkuMetricsResponse(
    Guid ProductId,
    string Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    PnlMetricsResponse Metrics);

public sealed record CategoryMetricsResponse(string Category, PnlMetricsResponse Metrics);

public sealed record UnavailableMetricResponse(string Code, string Title, string? Note);

public sealed record SummaryResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? Marketplace,
    PnlMetricsResponse Current,
    PnlMetricsResponse Previous,
    IReadOnlyList<MarketplaceMetricsResponse> ByMarketplace,
    IReadOnlyList<DailyMetricsResponse> Series,
    IReadOnlyList<SkuMetricsResponse> BySku,
    IReadOnlyList<CategoryMetricsResponse> ByCategory,
    IReadOnlyList<UnavailableMetricResponse> NotAvailable);
