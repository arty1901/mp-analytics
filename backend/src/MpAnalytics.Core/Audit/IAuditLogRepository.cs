namespace MpAnalytics.Core.Audit;

public interface IAuditLogRepository
{
    Task AddAsync(AuditLogEntry entry, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditLogEntry>> ListRecentAsync(int limit, CancellationToken cancellationToken);
}
