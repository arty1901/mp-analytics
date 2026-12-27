namespace MpAnalytics.Contracts.Dashboard;

public sealed record StockWarehouseBreakdownResponse(
    string Warehouse,
    int Quantity,
    int OosDays,
    int ObservedDays);

public sealed record StockSkuResponse(
    Guid ProductId,
    string Marketplace,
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
    IReadOnlyList<StockWarehouseBreakdownResponse> Warehouses);

public sealed record StockDailyResponse(
    DateOnly Date,
    bool Observed,
    int? StockUnits,
    int? OosSkuCount);

public sealed record StockWarehouseSummaryResponse(
    string Warehouse,
    int StockUnits,
    int SkuCount,
    int ZeroStockSkuCount,
    int OosDays,
    int ObservedDays);

public sealed record StocksResponse(
    DateOnly From,
    DateOnly To,
    string? Marketplace,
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
    IReadOnlyList<StockDailyResponse> Series,
    IReadOnlyList<StockWarehouseSummaryResponse> ByWarehouse,
    IReadOnlyList<StockSkuResponse> BySku);
