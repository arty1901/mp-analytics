using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Infrastructure.Persistence.Configurations;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class StocksRepository(AppDbContext dbContext) : IStocksRepository
{
    public async Task<StocksFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var startUtc = MoscowTime.DayStartUtc(fromDate);
        var endUtc = MoscowTime.DayEndUtcExclusive(toDate);

        var productsQuery = dbContext.Products.AsNoTracking();
        if (marketplace is { } selectedMarketplace)
        {
            productsQuery = productsQuery.Where(product => product.Marketplace == selectedMarketplace);
        }

        var productRows = await productsQuery
            .Select(product => new
            {
                product.Id,
                product.Marketplace,
                product.VendorCode,
                product.Title,
                product.Category,
            })
            .ToListAsync(cancellationToken);
        var products = productRows
            .Select(row => new StocksProductFact(
                row.Id,
                row.Marketplace,
                row.VendorCode,
                row.Title,
                row.Category))
            .ToList();

        var salesQuery = from sale in dbContext.Sales.AsNoTracking()
                         join product in dbContext.Products.AsNoTracking()
                             on sale.ProductId equals product.Id
                         where sale.SoldAt >= startUtc && sale.SoldAt < endUtc
                         select new
                         {
                             sale.SoldAt,
                             sale.FinishedPrice,
                             sale.Quantity,
                             sale.IsStorno,
                             product.Marketplace,
                             sale.ProductId,
                             sale.VendorCode,
                         };
        if (marketplace is { } selectedSaleMarketplace)
        {
            salesQuery = salesQuery.Where(row => row.Marketplace == selectedSaleMarketplace);
        }

        var saleRows = await salesQuery.ToListAsync(cancellationToken);
        var saleLines = saleRows
            .Select(row => new StocksSaleFact(
                row.SoldAt,
                row.FinishedPrice,
                row.Quantity,
                row.IsStorno,
                row.Marketplace,
                row.ProductId,
                row.VendorCode))
            .ToList();

        var costRows = await dbContext.CostHistories
            .AsNoTracking()
            .Where(cost => cost.EffectiveFrom <= toDate)
            .Select(cost => new
            {
                cost.Sku,
                cost.EffectiveFrom,
                cost.Cost,
                cost.PackagingCost,
                cost.OtherCosts,
            })
            .ToListAsync(cancellationToken);
        var costs = costRows
            .Select(row => new CostFact(
                row.Sku,
                row.EffectiveFrom,
                row.Cost,
                row.PackagingCost,
                row.OtherCosts))
            .ToList();

        var marketplaceDb = marketplace is { } selectedSnapshotMarketplace
            ? MarketplaceConverters.ToDb(selectedSnapshotMarketplace)
            : null;
        var dailySnapshots = await StockSnapshotQueries.GetDailyLatestAsync(
            dbContext,
            startUtc,
            endUtc,
            marketplaceDb,
            cancellationToken);
        var dailyFacts = dailySnapshots
            .Select(snapshot => new StockDayFact(
                snapshot.ProductId,
                snapshot.WarehouseName,
                MoscowTime.ToDate(snapshot.CapturedAt),
                snapshot.Quantity,
                snapshot.CapturedAt))
            .ToList();

        var latestSnapshots = await StockSnapshotQueries.GetLatestAsync(
            dbContext,
            endUtc,
            marketplaceDb,
            cancellationToken);
        var latestFacts = latestSnapshots
            .Select(snapshot => new StockLatestFact(
                snapshot.ProductId,
                snapshot.WarehouseName,
                snapshot.Quantity,
                snapshot.CapturedAt))
            .ToList();

        return new StocksFacts(products, saleLines, costs, dailyFacts, latestFacts);
    }
}
