namespace MpAnalytics.Core.Metrics;

public sealed record PnlMetrics(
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
