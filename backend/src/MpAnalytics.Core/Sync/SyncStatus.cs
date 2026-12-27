using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Sync;

public sealed record DataFreshness(
    DateTimeOffset? ProductsUpdatedAt,
    DateTimeOffset? PricesCapturedAt,
    DateTimeOffset? StocksCapturedAt,
    DateTimeOffset? OrdersSyncedAt,
    DateTimeOffset? SalesSyncedAt,
    DateTimeOffset? AdsSyncedAt = null);

public sealed record SyncAccount(
    Guid Id,
    Marketplace Marketplace,
    bool IsActive,
    bool HasCredentials);

public sealed record SyncStatus(
    SyncAccount? Account,
    SyncRun? ActiveRun,
    SyncRun? LatestRun,
    SyncRun? LastSuccessfulFull,
    SyncRun? LastSuccessfulOrdersStocks,
    IReadOnlyList<SyncRun> RecentRuns,
    DataFreshness Freshness);
