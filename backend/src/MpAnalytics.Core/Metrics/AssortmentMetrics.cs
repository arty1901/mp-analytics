using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public sealed class AssortmentOptions
{
    public const string SectionName = "Metrics:Assortment";

    public decimal AbcThresholdA { get; set; } = 80m;

    public decimal AbcThresholdB { get; set; } = 95m;

    public decimal XyzThresholdX { get; set; } = 10m;

    public decimal XyzThresholdY { get; set; } = 25m;
}

public enum AbcClass
{
    A,
    B,
    C,
}

public enum XyzClass
{
    X,
    Y,
    Z,
}

public sealed record AssortmentQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku);

public sealed record AssortmentProductFact(
    Guid Id,
    Marketplace Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    DateTimeOffset CreatedAt);

public sealed record AssortmentSaleFact(
    DateTimeOffset SoldAt,
    decimal FinishedPrice,
    int Quantity,
    bool IsStorno,
    Marketplace Marketplace,
    Guid ProductId,
    string? VendorCode);

public sealed record AssortmentStockFact(Guid ProductId, int Quantity);

public sealed record AssortmentFacts(
    IReadOnlyList<AssortmentProductFact> Products,
    IReadOnlyList<AssortmentSaleFact> SaleLines,
    IReadOnlyList<CostFact> Costs,
    IReadOnlyList<AssortmentStockFact> Stocks);

public sealed record AbcCounts(int A, int B, int C);

public sealed record XyzCounts(int X, int Y, int Z);

public sealed record AssortmentSkuMetrics(
    Guid ProductId,
    Marketplace Marketplace,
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
    AbcClass AbcRevenue,
    AbcClass AbcProfit,
    XyzClass Xyz,
    decimal? CoefficientOfVariationPercent,
    int LatestStock,
    bool DeadStock,
    bool IsNew);

public sealed record AssortmentDailyPoint(
    DateOnly Date,
    decimal GmvBought,
    decimal GrossProfit,
    int UnitsBought);

public sealed record AssortmentMetricsResult(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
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
    AbcCounts AbcRevenueCounts,
    AbcCounts AbcProfitCounts,
    XyzCounts XyzCounts,
    int DeadStockCount,
    int NewCount,
    IReadOnlyList<string> Categories,
    IReadOnlyList<AssortmentDailyPoint> Series,
    IReadOnlyList<AssortmentSkuMetrics> BySku);

public interface IAssortmentRepository
{
    Task<AssortmentFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}
