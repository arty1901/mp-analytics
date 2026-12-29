using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.Core.Reports;

public sealed class ReportService(
    IReportJobRepository repository,
    IFileStorage storage,
    IReportJobEnqueuer queue,
    ReportOptions options,
    TimeProvider timeProvider)
{
    public async Task<ReportCreateResult> CreateAsync(
        ReportCreateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.WorkspaceId == Guid.Empty)
        {
            return new ReportCreateResult(ReportCreateStatus.WorkspaceRequired, null);
        }

        var type = NormalizeType(request.Type);
        if (type is null)
        {
            return new ReportCreateResult(ReportCreateStatus.InvalidType, null);
        }

        if (MetricsValidation.ValidatePeriod(request.PeriodFrom, request.PeriodTo, options.MaxPeriodDays) is not null)
        {
            return new ReportCreateResult(ReportCreateStatus.InvalidPeriod, null);
        }

        if (ExceedsLength(request.Category, ReportJob.MaxCategoryLength)
            || ExceedsLength(request.Sku, ReportJob.MaxSkuLength)
            || ExceedsLength(request.Warehouse, ReportJob.MaxWarehouseLength)
            || ExceedsLength(request.Campaign, ReportJob.MaxCampaignLength))
        {
            return new ReportCreateResult(ReportCreateStatus.InvalidFilter, null);
        }

        var now = timeProvider.GetUtcNow();
        var job = ReportJob.Create(
            type,
            request.Marketplace,
            request.PeriodFrom,
            request.PeriodTo,
            request.RequestedBy,
            request.NotifyChatId,
            now,
            request.Category,
            request.Sku,
            request.Warehouse,
            request.Campaign,
            request.WorkspaceId);
        var auditDetails = string.IsNullOrWhiteSpace(request.AuditSource)
            ? $"type={type}"
            : $"type={type};source={request.AuditSource.Trim()}";
        var auditEntry = AuditLogEntry.Create(
            request.RequestedBy,
            AuditActions.ReportCreated,
            now,
            entityType: "report",
            entityId: job.Id.ToString(),
            details: auditDetails,
            correlationId: request.CorrelationId,
            workspaceId: request.WorkspaceId);
        await repository.AddAsync(job, cancellationToken, auditEntry);
        if (!queue.TryEnqueue(job.Id))
        {
            job.FailAbandoned(ReportJob.QueueUnavailableFailureMessage, timeProvider.GetUtcNow());
            await repository.SaveChangesAsync(CancellationToken.None);
            return new ReportCreateResult(ReportCreateStatus.QueueUnavailable, job);
        }

        return new ReportCreateResult(ReportCreateStatus.Created, job);
    }

    public Task<ReportJob?> GetAsync(Guid id, CancellationToken cancellationToken)
        => repository.FindByIdAsync(id, cancellationToken);

    public Task<IReadOnlyList<ReportJob>> ListAsync(int limit, CancellationToken cancellationToken)
        => repository.ListRecentAsync(Math.Clamp(limit, 1, 200), cancellationToken);

    public string? GetDownloadUrl(ReportJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Status != ReportStatus.Succeeded || job.ObjectKey is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        if (job.ExpiresAt is { } expiresAt && expiresAt <= now)
        {
            return null;
        }

        return storage.GetPresignedDownloadUrl(
            job.ObjectKey,
            TimeSpan.FromMinutes(options.DownloadUrlTtlMinutes));
    }

    private static string? NormalizeType(string? type)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return ReportJob.SummaryType;
        }

        var normalized = type.Trim().ToLowerInvariant();
        return ReportJob.IsSupportedType(normalized) ? normalized : null;
    }

    private static bool ExceedsLength(string? value, int maxLength)
        => !string.IsNullOrWhiteSpace(value) && value.Trim().Length > maxLength;
}
