namespace MpAnalytics.Core.Sync;

public readonly record struct SyncCounts(
    int Products,
    int Prices,
    int Stocks,
    int Orders,
    int Sales,
    int Ads = 0,
    int Funnel = 0,
    int Reviews = 0,
    int Questions = 0,
    int SearchQueries = 0,
    int FinanceOperations = 0,
    int Supplies = 0,
    int CompetitorPrices = 0)
{
    public static SyncCounts Zero => new(0, 0, 0, 0, 0, 0);
}
