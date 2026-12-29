using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Reports;

public sealed record ReportCreateRequest(
    string? Type,
    Marketplace? Marketplace,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    Guid? RequestedBy,
    long? NotifyChatId,
    string? Category = null,
    string? Sku = null,
    string? Warehouse = null,
    string? Campaign = null,
    string? CorrelationId = null,
    string? AuditSource = null,
    Guid WorkspaceId = default);

public enum ReportCreateStatus
{
    Created,
    InvalidType,
    InvalidPeriod,
    InvalidFilter,
    QueueUnavailable,
    WorkspaceRequired,
}

public sealed record ReportCreateResult(ReportCreateStatus Status, ReportJob? Job);

public enum ReportExecutionStatus
{
    NotFound,
    Skipped,
    Succeeded,
    Failed,
}

public sealed record ReportExecutionResult(
    ReportExecutionStatus Status,
    ReportJob? Job,
    byte[]? Content,
    Exception? Failure = null);

public sealed record ReportCleanupResult(int Expired, int Failed);
