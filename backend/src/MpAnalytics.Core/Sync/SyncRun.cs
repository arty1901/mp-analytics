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
        DateTimeOffset startedAt,
        string[]? blocks = null)
    {
        Id = id;
        AccountId = accountId;
        Type = type;
        Trigger = trigger;
        Status = SyncRunStatus.Running;
        StartedAt = startedAt;
        Blocks = blocks ?? [];
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public SyncRunType Type { get; private set; }

    public SyncTrigger Trigger { get; private set; }

    public SyncRunStatus Status { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public string[] Blocks { get; private set; } = [];

    public List<SyncIssue> Issues { get; private set; } = [];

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
        DateTimeOffset now,
        IReadOnlyList<string>? blocks = null)
    {
        if (type == SyncRunType.Selected)
        {
            throw new ArgumentException("Use StartSelected for selected sync runs.", nameof(type));
        }

        if (blocks is { Count: > 0 })
        {
            throw new ArgumentException("Blocks are only supported for selected sync runs.", nameof(blocks));
        }

        return new(Guid.CreateVersion7(), accountId, type, trigger, TruncateToMicroseconds(now));
    }

    public static SyncRun StartSelected(
        Guid accountId,
        IReadOnlyList<string> blocks,
        SyncTrigger trigger,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var normalized = blocks
            .Select(block => block?.Trim())
            .Where(block => !string.IsNullOrEmpty(block))
            .Distinct(StringComparer.Ordinal)
            .Select(block => block!)
            .ToArray();
        if (normalized.Length == 0)
        {
            throw new ArgumentException("At least one block is required.", nameof(blocks));
        }

        return new SyncRun(
            Guid.CreateVersion7(),
            accountId,
            SyncRunType.Selected,
            trigger,
            TruncateToMicroseconds(now),
            normalized);
    }

    public void AddIssue(SyncIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);
        EnsureRunning();
        var normalized = issue with
        {
            Message = TruncateIssueMessage(issue.Message),
        };
        if (!Issues.Contains(normalized))
        {
            Issues.Add(normalized);
        }
    }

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

    private static string TruncateIssueMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return "Ограничение синхронизации.";
        }

        var trimmed = message.Trim();
        const int maxLength = 500;
        return trimmed.Length <= maxLength
            ? trimmed
            : trimmed[..maxLength];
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
