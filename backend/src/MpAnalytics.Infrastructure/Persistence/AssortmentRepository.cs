using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Infrastructure.Persistence.Configurations;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AssortmentRepository(AppDbContext dbContext) : IAssortmentRepository
{
    public async Task<AssortmentFacts> GetFactsAsync(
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
                product.CreatedAt,
            })
            .ToListAsync(cancellationToken);
        var products = productRows
            .Select(row => new AssortmentProductFact(
                row.Id,
                row.Marketplace,
                row.VendorCode,
                row.Title,
                row.Category,
                row.CreatedAt))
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
            .Select(row => new AssortmentSaleFact(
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

        var latestSnapshots = await StockSnapshotQueries.GetLatestAsync(
            dbContext,
            endUtc,
            marketplace is { } snapshotMarketplace
                ? MarketplaceConverters.ToDb(snapshotMarketplace)
                : null,
            cancellationToken);
        var stocks = latestSnapshots
            .GroupBy(snapshot => snapshot.ProductId)
            .Select(group => new AssortmentStockFact(group.Key, group.Sum(snapshot => snapshot.Quantity)))
            .ToList();

        return new AssortmentFacts(products, saleLines, costs, stocks);
    }
}
