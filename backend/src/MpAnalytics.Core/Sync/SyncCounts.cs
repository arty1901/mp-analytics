namespace MpAnalytics.Core.Sync;

public readonly record struct SyncCounts(
    int Products,
    int Prices,
    int Stocks,
    int Orders,
    int Sales,
    int Ads = 0)
{
    public static SyncCounts Zero => new(0, 0, 0, 0, 0, 0);
}
