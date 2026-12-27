using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Sync;

public sealed record DataFreshness(
    DateTimeOffset? ProductsUpdatedAt,
    DateTimeOffset? PricesCapturedAt,
    DateTimeOffset? StocksCapturedAt,
    DateTimeOffset? OrdersSyncedAt,
    DateTimeOffset? SalesSyncedAt);

public sealed record SyncStatus(
    Account? Account,
    SyncRun? ActiveRun,
    SyncRun? LatestRun,
    SyncRun? LastSuccessfulFull,
    SyncRun? LastSuccessfulOrdersStocks,
    IReadOnlyList<SyncRun> RecentRuns,
    DataFreshness Freshness);
