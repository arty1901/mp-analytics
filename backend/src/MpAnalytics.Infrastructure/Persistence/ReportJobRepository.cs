using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class ReportJobRepository(AppDbContext dbContext) : IReportJobRepository
{
    public async Task AddAsync(
        ReportJob job,
        CancellationToken cancellationToken,
        AuditLogEntry? auditEntry = null)
    {
        dbContext.ReportJobs.Add(job);
        if (auditEntry is not null)
        {
            dbContext.AuditLogEntries.Add(auditEntry);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryStartAsync(
        Guid id,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var updated = await dbContext.ReportJobs
            .Where(job => job.Id == id && job.Status == ReportStatus.Queued)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, ReportStatus.Running)
                    .SetProperty(job => job.StartedAt, now),
                cancellationToken);
        return updated == 1;
    }

    public async Task<bool> TryFailAsync(
        Guid id,
        string errorMessage,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var normalizedError = string.IsNullOrWhiteSpace(errorMessage)
            ? ReportJob.DefaultFailureMessage
            : errorMessage.Trim();
        var updated = await dbContext.ReportJobs
            .Where(job => job.Id == id
                && (job.Status == ReportStatus.Queued || job.Status == ReportStatus.Running))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, ReportStatus.Failed)
                    .SetProperty(job => job.Error, normalizedError)
                    .SetProperty(job => job.CompletedAt, now),
                cancellationToken);
        return updated == 1;
    }

    public Task<ReportJob?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.ReportJobs.FirstOrDefaultAsync(job => job.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ReportJob>> ListRecentAsync(
        int limit,
        CancellationToken cancellationToken)
        => await dbContext.ReportJobs
            .AsNoTracking()
            .OrderByDescending(job => job.CreatedAt)
            .ThenByDescending(job => job.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ReportJob>> ListPendingDeliveriesAsync(
        int limit,
        CancellationToken cancellationToken)
        => await dbContext.ReportJobs
            .AsNoTracking()
            .Where(job => job.Status == ReportStatus.Succeeded
                && job.NotifyChatId != null
                && job.DeliveredAt == null
                && job.ObjectKey != null)
            .OrderBy(job => job.CompletedAt)
            .ThenBy(job => job.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ReportJob>> FindExpiredAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => await dbContext.ReportJobs
            .Where(job => job.Status == ReportStatus.Succeeded
                && job.ExpiresAt != null
                && job.ExpiresAt <= now)
            .ToListAsync(cancellationToken);

    public async Task<int> FailAbandonedAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var abandoned = await dbContext.ReportJobs
            .Where(job => job.Status == ReportStatus.Queued || job.Status == ReportStatus.Running)
            .ToListAsync(cancellationToken);
        foreach (var job in abandoned)
        {
            job.FailAbandoned(ReportJob.AbandonedFailureMessage, now);
        }

        if (abandoned.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return abandoned.Count;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
