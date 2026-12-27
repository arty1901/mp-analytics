using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Sync;
using Npgsql;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class SyncRunRepository(AppDbContext dbContext) : ISyncRunRepository
{
    public async Task<SyncRun?> TryStartAsync(
        Guid accountId,
        SyncRunType type,
        SyncTrigger trigger,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var run = SyncRun.Start(accountId, type, trigger, now);
        dbContext.SyncRuns.Add(run);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return run;
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            dbContext.Entry(run).State = EntityState.Detached;
            return null;
        }
    }

    public Task<SyncRun?> GetAsync(Guid runId, CancellationToken cancellationToken)
        => dbContext.SyncRuns.FirstOrDefaultAsync(run => run.Id == runId, cancellationToken);

    public Task<SyncRun?> GetActiveAsync(Guid accountId, CancellationToken cancellationToken)
        => dbContext.SyncRuns
            .AsNoTracking()
            .FirstOrDefaultAsync(
                run => run.AccountId == accountId && run.Status == SyncRunStatus.Running,
                cancellationToken);

    public async Task<SyncRun?> GetLatestSuccessfulAsync(
        Guid accountId,
        SyncRunType? type,
        CancellationToken cancellationToken)
    {
        var query = dbContext.SyncRuns
            .AsNoTracking()
            .Where(run => run.AccountId == accountId && run.Status == SyncRunStatus.Succeeded);
        if (type is not null)
        {
            query = query.Where(run => run.Type == type.Value);
        }

        return await query
            .OrderByDescending(run => run.FinishedAt)
            .ThenByDescending(run => run.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SyncRun>> GetRecentAsync(
        Guid accountId,
        int limit,
        CancellationToken cancellationToken)
        => await dbContext.SyncRuns
            .AsNoTracking()
            .Where(run => run.AccountId == accountId)
            .OrderByDescending(run => run.StartedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task<DateTimeOffset?> GetLastSuccessfulFinishedAtAsync(
        Guid accountId,
        CancellationToken cancellationToken)
        => dbContext.SyncRuns
            .AsNoTracking()
            .Where(run => run.AccountId == accountId && run.Status == SyncRunStatus.Succeeded)
            .MaxAsync(run => run.FinishedAt, cancellationToken);

    public async Task<int> FailAbandonedAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var runningRuns = await dbContext.SyncRuns
            .Where(run => run.Status == SyncRunStatus.Running)
            .ToListAsync(cancellationToken);
        foreach (var run in runningRuns)
        {
            run.FailAbandoned(now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return runningRuns.Count;
    }

    public Task<int> CountFailedSinceAsync(
        MpAnalytics.Core.Accounts.Marketplace? marketplace,
        DateTimeOffset since,
        CancellationToken cancellationToken)
    {
        var query = from run in dbContext.SyncRuns.AsNoTracking()
                    join account in dbContext.Accounts.AsNoTracking() on run.AccountId equals account.Id
                    where run.Status == SyncRunStatus.Failed && run.StartedAt >= since
                    select new { run.Id, account.Marketplace };
        if (marketplace is { } selectedMarketplace)
        {
            query = query.Where(row => row.Marketplace == selectedMarketplace);
        }

        return query.CountAsync(cancellationToken);
    }

    public Task SaveAsync(SyncRun run, CancellationToken cancellationToken)
    {
        if (dbContext.Entry(run).State == EntityState.Detached)
        {
            dbContext.SyncRuns.Update(run);
        }

        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
