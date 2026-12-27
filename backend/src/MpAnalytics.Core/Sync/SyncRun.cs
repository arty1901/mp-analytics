namespace MpAnalytics.Core.Sync;

public sealed class SyncRun
{
    public const int MaxErrorMessageLength = 2000;
    public const string QueueUnavailableFailureMessage = "Sync queue is unavailable.";

    private SyncRun()
    {
    }

    private SyncRun(
        Guid id,
        Guid accountId,
        SyncRunType type,
        SyncTrigger trigger,
        DateTimeOffset startedAt)
    {
        Id = id;
        AccountId = accountId;
        Type = type;
        Trigger = trigger;
        Status = SyncRunStatus.Running;
        StartedAt = startedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public SyncRunType Type { get; private set; }

    public SyncTrigger Trigger { get; private set; }

    public SyncRunStatus Status { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public string? ErrorMessage { get; private set; }

    public int ProductsSynced { get; private set; }

    public int PricesSynced { get; private set; }

    public int StocksSynced { get; private set; }

    public int OrdersSynced { get; private set; }

    public int SalesSynced { get; private set; }

    public int AdsSynced { get; private set; }

    public int FunnelSynced { get; private set; }

    public int ReviewsSynced { get; private set; }

    public int QuestionsSynced { get; private set; }

    public int SearchQueriesSynced { get; private set; }

    public int FinanceOperationsSynced { get; private set; }

    public int SuppliesSynced { get; private set; }

    public int CompetitorPricesSynced { get; private set; }

    public SyncCounts Counts => new(
        ProductsSynced,
        PricesSynced,
        StocksSynced,
        OrdersSynced,
        SalesSynced,
        AdsSynced,
        FunnelSynced,
        ReviewsSynced,
        QuestionsSynced,
        SearchQueriesSynced,
        FinanceOperationsSynced,
        SuppliesSynced,
        CompetitorPricesSynced);

    public static SyncRun Start(
        Guid accountId,
        SyncRunType type,
        SyncTrigger trigger,
        DateTimeOffset now)
        => new(Guid.CreateVersion7(), accountId, type, trigger, TruncateToMicroseconds(now));

    public void Complete(SyncCounts counts, DateTimeOffset now)
    {
        EnsureRunning();
        ApplyCounts(counts);
        Status = SyncRunStatus.Succeeded;
        FinishedAt = now;
        ErrorMessage = null;
    }

    public void Fail(string errorMessage, SyncCounts counts, DateTimeOffset now)
    {
        EnsureRunning();
        ApplyCounts(counts);
        Status = SyncRunStatus.Failed;
        FinishedAt = now;
        ErrorMessage = Truncate(errorMessage);
    }

    public void FailAbandoned(DateTimeOffset now)
        => Fail("Sync run was interrupted by a service restart.", SyncCounts.Zero, now);

    private void EnsureRunning()
    {
        if (Status != SyncRunStatus.Running)
        {
            throw new InvalidOperationException("Sync run is not running.");
        }
    }

    private void ApplyCounts(SyncCounts counts)
    {
        ProductsSynced = counts.Products;
        PricesSynced = counts.Prices;
        StocksSynced = counts.Stocks;
        OrdersSynced = counts.Orders;
        SalesSynced = counts.Sales;
        AdsSynced = counts.Ads;
        FunnelSynced = counts.Funnel;
        ReviewsSynced = counts.Reviews;
        QuestionsSynced = counts.Questions;
        SearchQueriesSynced = counts.SearchQueries;
        FinanceOperationsSynced = counts.FinanceOperations;
        SuppliesSynced = counts.Supplies;
        CompetitorPricesSynced = counts.CompetitorPrices;
    }

    private static DateTimeOffset TruncateToMicroseconds(DateTimeOffset value)
    {
        var remainder = value.UtcTicks % 10;
        return remainder == 0
            ? value
            : new DateTimeOffset(value.UtcTicks - remainder, TimeSpan.Zero);
    }

    private static string Truncate(string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            return "Unknown error.";
        }

        var trimmed = errorMessage.Trim();
        return trimmed.Length <= MaxErrorMessageLength
            ? trimmed
            : trimmed[..MaxErrorMessageLength];
    }
}
