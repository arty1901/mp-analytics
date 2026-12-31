using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Sync;

public sealed record DataFreshness(
    DateTimeOffset? ProductsUpdatedAt,
    DateTimeOffset? PricesCapturedAt,
    DateTimeOffset? StocksCapturedAt,
    DateTimeOffset? OrdersSyncedAt,
    DateTimeOffset? SalesSyncedAt,
    DateTimeOffset? AdsSyncedAt = null,
    DateTimeOffset? FunnelSyncedAt = null,
    DateTimeOffset? ReviewsSyncedAt = null,
    DateTimeOffset? QuestionsSyncedAt = null,
    DateTimeOffset? SearchQueriesSyncedAt = null,
    DateTimeOffset? FinanceSyncedAt = null,
    DateTimeOffset? SuppliesSyncedAt = null,
    DateTimeOffset? CompetitorPricesSyncedAt = null);

public sealed record SyncAccount(
    Guid Id,
    Marketplace Marketplace,
    bool IsActive,
    bool HasCredentials,
    bool HasPerformanceKey = false);

public sealed record SyncBlockStatus(
    SyncBlockDefinition Definition,
    bool Available,
    string? UnavailableReason,
    DateTimeOffset? FreshnessAt);

public sealed record SyncStatus(
    SyncAccount? Account,
    SyncRun? ActiveRun,
    SyncRun? LatestRun,
    SyncRun? LastSuccessfulFull,
    SyncRun? LastSuccessfulOrdersStocks,
    IReadOnlyList<SyncRun> RecentRuns,
    DataFreshness Freshness,
    IReadOnlyList<SyncBlockStatus>? Blocks = null);
