using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Audit;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AuditLogRepository(AppDbContext dbContext) : IAuditLogRepository
{
    public async Task AddAsync(AuditLogEntry entry, CancellationToken cancellationToken)
    {
        dbContext.AuditLogEntries.Add(entry);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditLogEntry>> ListRecentAsync(
        int limit,
        CancellationToken cancellationToken)
        => await dbContext.AuditLogEntries
            .AsNoTracking()
            .OrderByDescending(entry => entry.OccurredAt)
            .ThenByDescending(entry => entry.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
}
