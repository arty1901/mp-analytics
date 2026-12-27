namespace MpAnalytics.Contracts.Reports;

public sealed record CreateReportRequest(
    string? Type,
    string? Marketplace,
    string? DateFrom,
    string? DateTo,
    string? Category = null,
    string? Sku = null,
    string? Warehouse = null,
    string? Campaign = null);

public sealed record ReportJobResponse(
    Guid Id,
    string Type,
    string? Marketplace,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    string Status,
    string? FileName,
    long? SizeBytes,
    string? DownloadUrl,
    string? Error,
    Guid? RequestedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? DeliveredAt,
    string? DeliveryError,
    string? Category,
    string? Sku,
    string? Warehouse,
    string? Campaign);
