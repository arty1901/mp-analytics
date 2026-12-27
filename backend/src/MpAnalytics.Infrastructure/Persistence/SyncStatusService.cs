using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class SyncStatusService(AppDbContext dbContext) : ISyncStatusService
{
    private const string StatusRunsSql = """
        SELECT run.*
        FROM sync_runs run
        WHERE run.id IN (
            SELECT id FROM (
                SELECT id FROM sync_runs
                WHERE account_id = {0}
                ORDER BY started_at DESC
                LIMIT 10
            ) recent
            UNION
            SELECT id FROM sync_runs
            WHERE account_id = {0} AND status = 'running'
            UNION
            SELECT id FROM (
                SELECT id FROM sync_runs
                WHERE account_id = {0} AND status = 'succeeded' AND type = 'full'
                ORDER BY finished_at DESC NULLS LAST, started_at DESC
                LIMIT 1
            ) latest_full
            UNION
            SELECT id FROM (
                SELECT id FROM sync_runs
                WHERE account_id = {0} AND status = 'succeeded' AND type = 'orders_stocks'
                ORDER BY finished_at DESC NULLS LAST, started_at DESC
                LIMIT 1
            ) latest_orders_stocks
        )
        """;

    public async Task<SyncStatus> GetAsync(
        Marketplace marketplace,
        CancellationToken cancellationToken)
    {
        var account = await dbContext.Accounts
            .AsNoTracking()
            .Where(candidate => candidate.Marketplace == marketplace
                && candidate.Name == Account.DefaultName)
            .Select(candidate => new
            {
                candidate.Id,
                candidate.Marketplace,
                candidate.IsActive,
                HasCredentials = candidate.EncryptedCredentials != null
                    && candidate.EncryptedCredentials != "",
                ProductsUpdatedAt = dbContext.Products
                    .Where(product => product.AccountId == candidate.Id)
                    .Max(product => (DateTimeOffset?)product.UpdatedAt),
                PricesCapturedAt = dbContext.PriceSnapshots
                    .Where(snapshot => snapshot.AccountId == candidate.Id)
                    .Max(snapshot => (DateTimeOffset?)snapshot.CapturedAt),
                StocksCapturedAt = dbContext.StockSnapshots
                    .Where(snapshot => snapshot.AccountId == candidate.Id)
                    .Max(snapshot => (DateTimeOffset?)snapshot.CapturedAt),
                OrdersSyncedAt = dbContext.Orders
                    .Where(order => order.AccountId == candidate.Id)
                    .Max(order => (DateTimeOffset?)order.UpdatedAt),
                SalesSyncedAt = dbContext.Sales
                    .Where(sale => sale.AccountId == candidate.Id)
                    .Max(sale => (DateTimeOffset?)sale.UpdatedAt),
                AdsSyncedAt = dbContext.AdStats
                    .Where(stat => stat.AccountId == candidate.Id)
                    .Max(stat => (DateTimeOffset?)stat.UpdatedAt),
                FunnelSyncedAt = dbContext.FunnelDaily
                    .Where(row => row.AccountId == candidate.Id)
                    .Max(row => (DateTimeOffset?)row.UpdatedAt),
                ReviewsSyncedAt = dbContext.Reviews
                    .Where(row => row.AccountId == candidate.Id)
                    .Max(row => (DateTimeOffset?)row.UpdatedAt),
                QuestionsSyncedAt = dbContext.Questions
                    .Where(row => row.AccountId == candidate.Id)
                    .Max(row => (DateTimeOffset?)row.UpdatedAt),
                SearchQueriesSyncedAt = dbContext.SearchQueriesDaily
                    .Where(row => row.AccountId == candidate.Id)
                    .Max(row => (DateTimeOffset?)row.UpdatedAt),
                FinanceSyncedAt = dbContext.FinanceOperations
                    .Where(row => row.AccountId == candidate.Id)
                    .Max(row => (DateTimeOffset?)row.UpdatedAt),
                SuppliesSyncedAt = dbContext.Supplies
                    .Where(row => row.AccountId == candidate.Id)
                    .Max(row => (DateTimeOffset?)row.UpdatedAt),
                CompetitorPricesSyncedAt = dbContext.CompetitorPrices
                    .Where(row => row.AccountId == candidate.Id)
                    .Max(row => (DateTimeOffset?)row.UpdatedAt),
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (account is null)
        {
            return new SyncStatus(
                Account: null,
                ActiveRun: null,
                LatestRun: null,
                LastSuccessfulFull: null,
                LastSuccessfulOrdersStocks: null,
                RecentRuns: [],
                Freshness: new DataFreshness(null, null, null, null, null, null));
        }

        var runs = await dbContext.SyncRuns
            .FromSqlRaw(StatusRunsSql, account.Id)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var recentRuns = runs
            .OrderByDescending(run => run.StartedAt)
            .ThenByDescending(run => run.Id)
            .Take(10)
            .ToList();

        return new SyncStatus(
            new SyncAccount(
                account.Id,
                account.Marketplace,
                account.IsActive,
                account.HasCredentials),
            runs.FirstOrDefault(run => run.Status == SyncRunStatus.Running),
            recentRuns.Count > 0 ? recentRuns[0] : null,
            FindLatestSuccessful(runs, SyncRunType.Full),
            FindLatestSuccessful(runs, SyncRunType.OrdersStocks),
            recentRuns,
            new DataFreshness(
                account.ProductsUpdatedAt,
                account.PricesCapturedAt,
                account.StocksCapturedAt,
                account.OrdersSyncedAt,
                account.SalesSyncedAt,
                account.AdsSyncedAt,
                account.FunnelSyncedAt,
                account.ReviewsSyncedAt,
                account.QuestionsSyncedAt,
                account.SearchQueriesSyncedAt,
                account.FinanceSyncedAt,
                account.SuppliesSyncedAt,
                account.CompetitorPricesSyncedAt));
    }

    private static SyncRun? FindLatestSuccessful(IEnumerable<SyncRun> runs, SyncRunType type)
        => runs
            .Where(run => run.Status == SyncRunStatus.Succeeded && run.Type == type)
            .OrderByDescending(run => run.FinishedAt)
            .ThenByDescending(run => run.StartedAt)
            .FirstOrDefault();
}
