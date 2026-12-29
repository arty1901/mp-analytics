using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Reports;

public sealed class ReportJob
{
    public const string SummaryType = "summary";
    public const string AssortmentType = "assortment";
    public const string StocksType = "stocks";
    public const string AdsType = "ads";
    public const string FunnelType = "funnel";
    public const string ReviewsType = "reviews";
    public const string SearchType = "search";
    public const string FinanceType = "finance";
    public const string SuppliesType = "supplies";
    public const string PricesType = "prices";

    public static IReadOnlyList<string> SupportedTypes { get; } =
    [
        SummaryType,
        AssortmentType,
        StocksType,
        AdsType,
        FunnelType,
        ReviewsType,
        SearchType,
        FinanceType,
        SuppliesType,
        PricesType,
    ];

    public static bool IsSupportedType(string? normalizedType)
        => normalizedType is not null
            && SupportedTypes.Contains(normalizedType, StringComparer.Ordinal);
    public const int MaxTypeLength = 32;
    public const int MaxCategoryLength = 256;
    public const int MaxSkuLength = 128;
    public const int MaxWarehouseLength = 256;
    public const int MaxCampaignLength = 128;
    public const string DefaultFailureMessage = "Не удалось сформировать отчёт.";
    public const string AbandonedFailureMessage = "Приложение перезапущено до формирования отчёта.";
    public const string QueueUnavailableFailureMessage = "Очередь отчётов переполнена. Попробуйте позже.";
    public const string ShutdownFailureMessage = "Приложение остановлено до формирования отчёта.";

    private ReportJob()
    {
        Type = string.Empty;
    }

    private ReportJob(
        Guid id,
        Guid workspaceId,
        string type,
        Marketplace? marketplace,
        DateOnly periodFrom,
        DateOnly periodTo,
        Guid? requestedBy,
        long? notifyChatId,
        DateTimeOffset now,
        string? category,
        string? sku,
        string? warehouse,
        string? campaign)
    {
        Id = id;
        WorkspaceId = workspaceId;
        Type = type;
        Marketplace = marketplace;
        PeriodFrom = periodFrom;
        PeriodTo = periodTo;
        Status = ReportStatus.Queued;
        RequestedBy = requestedBy;
        NotifyChatId = notifyChatId;
        CreatedAt = now;
        Category = category;
        Sku = sku;
        Warehouse = warehouse;
        Campaign = campaign;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string Type { get; private set; }

    public Marketplace? Marketplace { get; private set; }

    public DateOnly PeriodFrom { get; private set; }

    public DateOnly PeriodTo { get; private set; }

    public string? Category { get; private set; }

    public string? Sku { get; private set; }

    public string? Warehouse { get; private set; }

    public string? Campaign { get; private set; }

    public ReportStatus Status { get; private set; }

    public string? ObjectKey { get; private set; }

    public string? FileName { get; private set; }

    public long? SizeBytes { get; private set; }

    public string? Error { get; private set; }

    public Guid? RequestedBy { get; private set; }

    public long? NotifyChatId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public string? DeliveryError { get; private set; }

    public static ReportJob Create(
        string type,
        Marketplace? marketplace,
        DateOnly periodFrom,
        DateOnly periodTo,
        Guid? requestedBy,
        long? notifyChatId,
        DateTimeOffset now,
        string? category = null,
        string? sku = null,
        string? warehouse = null,
        string? campaign = null,
        Guid workspaceId = default)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            throw new ArgumentException("Report type must not be empty.", nameof(type));
        }

        var normalizedType = type.Trim().ToLowerInvariant();
        if (normalizedType.Length > MaxTypeLength)
        {
            throw new ArgumentException(
                $"Report type must be at most {MaxTypeLength} characters long.",
                nameof(type));
        }

        if (periodFrom > periodTo)
        {
            throw new ArgumentOutOfRangeException(
                nameof(periodFrom),
                periodFrom,
                "Report period start must not be after period end.");
        }

        if (notifyChatId is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(notifyChatId),
                notifyChatId,
                "Notify chat id must be positive.");
        }

        return new ReportJob(
            Guid.CreateVersion7(),
            workspaceId,
            normalizedType,
            marketplace,
            periodFrom,
            periodTo,
            requestedBy is { } actor && actor != Guid.Empty ? actor : null,
            notifyChatId,
            now,
            NormalizeFilter(category, MaxCategoryLength, nameof(category)),
            NormalizeFilter(sku, MaxSkuLength, nameof(sku)),
            NormalizeFilter(warehouse, MaxWarehouseLength, nameof(warehouse)),
            NormalizeFilter(campaign, MaxCampaignLength, nameof(campaign)));
    }

    public void Start(DateTimeOffset now)
    {
        if (Status != ReportStatus.Queued)
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot be started.");
        }

        Status = ReportStatus.Running;
        StartedAt = now;
    }

    public void Complete(
        string objectKey,
        string fileName,
        long sizeBytes,
        DateTimeOffset expiresAt,
        DateTimeOffset now)
    {
        if (Status != ReportStatus.Running)
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot be completed.");
        }

        if (string.IsNullOrWhiteSpace(objectKey) || string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("Object key and file name must not be empty.");
        }

        if (sizeBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeBytes), sizeBytes, "Size must not be negative.");
        }

        Status = ReportStatus.Succeeded;
        ObjectKey = objectKey.Trim();
        FileName = fileName.Trim();
        SizeBytes = sizeBytes;
        ExpiresAt = expiresAt;
        CompletedAt = now;
        Error = null;
    }

    public void Fail(string error, DateTimeOffset now)
    {
        if (Status != ReportStatus.Running)
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot fail.");
        }

        Status = ReportStatus.Failed;
        Error = NormalizeError(error);
        CompletedAt = now;
    }

    public void FailAbandoned(string error, DateTimeOffset now)
    {
        if (Status is not (ReportStatus.Queued or ReportStatus.Running))
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot be marked abandoned.");
        }

        Status = ReportStatus.Failed;
        Error = NormalizeError(error);
        CompletedAt = now;
    }

    public void Expire()
    {
        if (Status != ReportStatus.Succeeded)
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot expire.");
        }

        Status = ReportStatus.Expired;
        ObjectKey = null;
    }

    public void RewriteObjectKey(string objectKey)
    {
        if (Status != ReportStatus.Succeeded)
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot have its object key rewritten.");
        }

        if (string.IsNullOrWhiteSpace(objectKey))
        {
            throw new ArgumentException("Object key must not be empty.", nameof(objectKey));
        }

        ObjectKey = objectKey.Trim();
    }

    public void ClearExpiredObjectKey()
    {
        if (Status != ReportStatus.Expired)
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot clear its expired object key.");
        }

        ObjectKey = null;
    }

    public void MarkFailedForMigration(string error, DateTimeOffset now)
    {
        if (Status == ReportStatus.Expired)
        {
            return;
        }

        Status = ReportStatus.Failed;
        Error = NormalizeError(error);
        ObjectKey = null;
        CompletedAt = now;
    }

    public void RecordDelivery(DateTimeOffset now)
    {
        if (Status != ReportStatus.Succeeded)
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot record delivery.");
        }

        DeliveredAt = now;
        DeliveryError = null;
    }

    public void RecordDeliveryError(string error)
    {
        if (Status != ReportStatus.Succeeded)
        {
            throw new InvalidOperationException(
                $"Report job in status '{Status}' cannot record a delivery error.");
        }

        DeliveryError = NormalizeError(error);
    }

    private static string NormalizeError(string? error)
        => string.IsNullOrWhiteSpace(error) ? DefaultFailureMessage : error.Trim();

    private static string? NormalizeFilter(string? value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException(
                $"Filter must be at most {maxLength} characters long.",
                parameterName);
        }

        return trimmed;
    }
}
