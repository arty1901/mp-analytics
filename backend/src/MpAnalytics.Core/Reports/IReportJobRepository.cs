using MpAnalytics.Core.Audit;

namespace MpAnalytics.Core.Reports;

public interface IReportJobRepository
{
    Task AddAsync(
        ReportJob job,
        CancellationToken cancellationToken,
        AuditLogEntry? auditEntry = null);

    Task<bool> TryStartAsync(
        Guid id,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<bool> TryFailAsync(
        Guid id,
        string errorMessage,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<ReportJob?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReportJob>> ListRecentAsync(int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReportJob>> ListPendingDeliveriesAsync(
        int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ReportJob>> FindExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> FailAbandonedAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
