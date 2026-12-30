namespace MpAnalytics.Contracts.Sync;

public sealed record SyncRequest(
    string? Type,
    string? Marketplace = null,
    IReadOnlyList<string>? Blocks = null);

public sealed record SyncStartResponse(
    Guid RunId,
    string Type,
    string Status,
    DateTimeOffset StartedAt,
    IReadOnlyList<string>? Blocks = null);

public sealed record SyncCountsResponse(
    int Products,
    int Prices,
    int Stocks,
    int Orders,
    int Sales,
    int Ads,
    int Funnel = 0,
    int Reviews = 0,
    int Questions = 0,
    int SearchQueries = 0,
    int FinanceOperations = 0,
    int Supplies = 0,
    int CompetitorPrices = 0);

public sealed record SyncIssueResponse(
    string BlockKey,
    string BlockTitle,
    string Severity,
    string Message);

public sealed record SyncRunResponse(
    Guid Id,
    string Type,
    string Trigger,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    long? DurationMs,
    string? Error,
    SyncCountsResponse Counts,
    IReadOnlyList<string>? Blocks = null,
    IReadOnlyList<SyncIssueResponse>? Issues = null);

public sealed record SyncRequirementResponse(
    string Kind,
    string Title,
    string Description);

public sealed record SyncRestrictionResponse(
    string Kind,
    string Title,
    string Description);

public sealed record SyncBlockResponse(
    string Key,
    string Section,
    string Title,
    bool Available,
    string? UnavailableReason,
    IReadOnlyList<SyncRequirementResponse> Requirements,
    IReadOnlyList<SyncRestrictionResponse> Restrictions,
    DateTimeOffset? FreshnessAt);

public sealed record SyncAccountResponse(
    Guid Id,
    string Marketplace,
    bool IsActive,
    bool HasCredentials,
    bool HasPerformanceKey = false);

public sealed record SyncFreshnessResponse(
    DateTimeOffset? ProductsUpdatedAt,
    DateTimeOffset? PricesCapturedAt,
    DateTimeOffset? StocksCapturedAt,
    DateTimeOffset? OrdersSyncedAt,
    DateTimeOffset? SalesSyncedAt,
    DateTimeOffset? AdsSyncedAt,
    DateTimeOffset? FunnelSyncedAt = null,
    DateTimeOffset? ReviewsSyncedAt = null,
    DateTimeOffset? QuestionsSyncedAt = null,
    DateTimeOffset? SearchQueriesSyncedAt = null,
    DateTimeOffset? FinanceSyncedAt = null,
    DateTimeOffset? SuppliesSyncedAt = null,
    DateTimeOffset? CompetitorPricesSyncedAt = null);

public sealed record SyncStatusResponse(
    SyncAccountResponse? Account,
    SyncRunResponse? ActiveRun,
    SyncRunResponse? LatestRun,
    SyncRunResponse? LastSuccessfulFull,
    SyncRunResponse? LastSuccessfulOrdersStocks,
    IReadOnlyList<SyncRunResponse> RecentRuns,
    SyncFreshnessResponse Freshness,
    IReadOnlyList<SyncBlockResponse>? Blocks = null);
