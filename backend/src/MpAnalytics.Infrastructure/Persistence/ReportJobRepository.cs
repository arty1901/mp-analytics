using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class ReportJobRepository(AppDbContext dbContext) : IReportJobRepository
{
    public async Task AddAsync(ReportJob job, CancellationToken cancellationToken)
    {
        dbContext.ReportJobs.Add(job);
        await dbContext.SaveChangesAsync(cancellationToken);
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
