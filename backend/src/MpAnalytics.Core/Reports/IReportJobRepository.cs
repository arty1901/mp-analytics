namespace MpAnalytics.Core.Reports;

public interface IReportJobRepository
{
    Task AddAsync(ReportJob job, CancellationToken cancellationToken);

    Task<ReportJob?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReportJob>> ListRecentAsync(int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReportJob>> FindExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> FailAbandonedAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
