using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public sealed record StocksQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    string? Warehouse);

public sealed record StocksProductFact(
    Guid Id,
    Marketplace Marketplace,
    string? VendorCode,
    string? Title,
    string? Category);

public sealed record StocksSaleFact(
    DateTimeOffset SoldAt,
    decimal FinishedPrice,
    int Quantity,
    bool IsStorno,
    Marketplace Marketplace,
    Guid ProductId,
    string? VendorCode);

public sealed record StockDayFact(
    Guid ProductId,
    string WarehouseName,
    DateOnly Day,
    int Quantity,
    DateTimeOffset CapturedAt);

public sealed record StockLatestFact(
    Guid ProductId,
    string WarehouseName,
    int Quantity,
    DateTimeOffset CapturedAt);

public sealed record StocksFacts(
    IReadOnlyList<StocksProductFact> Products,
    IReadOnlyList<StocksSaleFact> SaleLines,
    IReadOnlyList<CostFact> Costs,
    IReadOnlyList<StockDayFact> DailySnapshots,
    IReadOnlyList<StockLatestFact> LatestSnapshots);

public sealed record StockWarehouseBreakdown(
    string WarehouseName,
    int Quantity,
    int OosDays,
    int ObservedDays);

public sealed record StockSkuMetrics(
    Guid ProductId,
    Marketplace Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    bool StockKnown,
    int CurrentStock,
    decimal? DaysOfCover,
    decimal? TurnoverDays,
    decimal AvgDailySales,
    int OosDays,
    int ObservedDays,
    decimal LostSalesUnits,
    decimal LostSalesEstimate,
    decimal GmvBought,
    decimal Cogs,
    decimal StockValue,
    int StockUnitsWithoutCost,
    bool CogsComplete,
    IReadOnlyList<StockWarehouseBreakdown> Warehouses);

public sealed record StockDailyPoint(
    DateOnly Date,
    bool Observed,
    int? StockUnits,
    int? OosSkuCount);

public sealed record StockWarehouseSummary(
    string WarehouseName,
    int StockUnits,
    int SkuCount,
    int ZeroStockSkuCount,
    int OosDays,
    int ObservedDays);

public sealed record StocksMetricsResult(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    string? Warehouse,
    int TotalStockUnits,
    decimal TotalStockValue,
    int StockUnitsWithoutCost,
    int SkuCount,
    int ZeroStockSkuCount,
    int TotalOosDays,
    decimal LostSalesUnits,
    decimal LostSalesEstimate,
    int ObservedDays,
    DateTimeOffset? LatestCapturedAt,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Warehouses,
    IReadOnlyList<StockDailyPoint> Series,
    IReadOnlyList<StockWarehouseSummary> ByWarehouse,
    IReadOnlyList<StockSkuMetrics> BySku);

public interface IStocksRepository
{
    Task<StocksFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}
