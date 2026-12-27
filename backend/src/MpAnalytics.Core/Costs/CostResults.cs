namespace MpAnalytics.Core.Costs;

public enum CostUpdateStatus
{
    Updated,
    EmptySku,
    InvalidValues,
}

public sealed record CostUpdateResult(CostUpdateStatus Status, CostHistory? Cost = null);

public sealed record CostSkuView(
    string Sku,
    CostHistory? Current,
    IReadOnlyList<CostHistory> History);
