using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class SyncStatusService(
    AppDbContext dbContext,
    IAccountRepository accountRepository,
    ISyncRunRepository syncRunRepository) : ISyncStatusService
{
    public async Task<SyncStatus> GetAsync(
        Marketplace marketplace,
        CancellationToken cancellationToken)
    {
        var account = await accountRepository.FindDefaultAsync(marketplace, cancellationToken);
        if (account is null)
        {
            return new SyncStatus(
                Account: null,
                ActiveRun: null,
                LatestRun: null,
                LastSuccessfulFull: null,
                LastSuccessfulOrdersStocks: null,
                RecentRuns: [],
                Freshness: new DataFreshness(null, null, null, null, null));
        }

        var activeRun = await syncRunRepository.GetActiveAsync(account.Id, cancellationToken);
        var recentRuns = await syncRunRepository.GetRecentAsync(account.Id, limit: 10, cancellationToken);
        var lastSuccessfulFull = await syncRunRepository.GetLatestSuccessfulAsync(
            account.Id,
            SyncRunType.Full,
            cancellationToken);
        var lastSuccessfulOrdersStocks = await syncRunRepository.GetLatestSuccessfulAsync(
            account.Id,
            SyncRunType.OrdersStocks,
            cancellationToken);

        var freshness = new DataFreshness(
            await dbContext.Products
                .Where(product => product.AccountId == account.Id)
                .MaxAsync(product => (DateTimeOffset?)product.UpdatedAt, cancellationToken),
            await dbContext.PriceSnapshots
                .Where(snapshot => snapshot.AccountId == account.Id)
                .MaxAsync(snapshot => (DateTimeOffset?)snapshot.CapturedAt, cancellationToken),
            await dbContext.StockSnapshots
                .Where(snapshot => snapshot.AccountId == account.Id)
                .MaxAsync(snapshot => (DateTimeOffset?)snapshot.CapturedAt, cancellationToken),
            await dbContext.Orders
                .Where(order => order.AccountId == account.Id)
                .MaxAsync(order => (DateTimeOffset?)order.UpdatedAt, cancellationToken),
            await dbContext.Sales
                .Where(sale => sale.AccountId == account.Id)
                .MaxAsync(sale => (DateTimeOffset?)sale.UpdatedAt, cancellationToken));

        return new SyncStatus(
            account,
            activeRun,
            recentRuns.Count > 0 ? recentRuns[0] : null,
            lastSuccessfulFull,
            lastSuccessfulOrdersStocks,
            recentRuns,
            freshness);
    }
}
