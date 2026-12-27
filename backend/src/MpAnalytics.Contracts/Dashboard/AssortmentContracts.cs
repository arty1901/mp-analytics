namespace MpAnalytics.Contracts.Dashboard;

public sealed record AbcCountsResponse(int A, int B, int C);

public sealed record XyzCountsResponse(int X, int Y, int Z);

public sealed record AssortmentSkuResponse(
    Guid ProductId,
    string Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    decimal GmvBought,
    decimal Cogs,
    decimal GrossProfit,
    decimal? GrossMarginPercent,
    decimal? GmvSharePercent,
    decimal? GrossProfitSharePercent,
    int UnitsBought,
    int UnitsWithoutCost,
    bool CogsComplete,
    string AbcRevenue,
    string AbcProfit,
    string Xyz,
    decimal? CoefficientOfVariationPercent,
    int LatestStock,
    bool DeadStock,
    bool IsNew);

public sealed record AssortmentDailyResponse(
    DateOnly Date,
    decimal GmvBought,
    decimal GrossProfit,
    int UnitsBought);

public sealed record AssortmentResponse(
    DateOnly From,
    DateOnly To,
    string? Marketplace,
    string? Category,
    string? Sku,
    decimal AbcThresholdA,
    decimal AbcThresholdB,
    decimal XyzThresholdX,
    decimal XyzThresholdY,
    int ProductCount,
    decimal GmvBought,
    decimal Cogs,
    decimal GrossProfit,
    decimal? GrossMarginPercent,
    int UnitsWithoutCost,
    bool CogsComplete,
    AbcCountsResponse AbcRevenueCounts,
    AbcCountsResponse AbcProfitCounts,
    XyzCountsResponse XyzCounts,
    int DeadStockCount,
    int NewCount,
    IReadOnlyList<string> Categories,
    IReadOnlyList<AssortmentDailyResponse> Series,
    IReadOnlyList<AssortmentSkuResponse> BySku);
